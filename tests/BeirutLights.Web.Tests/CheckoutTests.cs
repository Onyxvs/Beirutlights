using System.Net;
using System.Text.RegularExpressions;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BeirutLights.Web.Tests;

/// <summary>Checkout and orders end to end (real pipeline, throwaway SQLite database, captured emails).</summary>
public sealed partial class CheckoutTests : IDisposable
{
    private const int Beirut = 1210;
    private const int Freez = 510;
    private const string Amman = "عمّان";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"beirutlights-co-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly CapturingEmailSender _mail = new();

    public CheckoutTests() : this(nativeCart: true, governorates: null) { }

    private CheckoutTests(bool nativeCart, string? governorates)
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Store", $"Data Source={_dbPath}");
            b.UseSetting("Database:Provider", "Sqlite"); // never the developer's PostgreSQL
            b.UseSetting("Store:UseSnapshotOnly", "true");
            b.UseSetting("Analytics:FacebookPixelId", "");
            b.UseSetting("RateLimits:AuthPerMinute", "1000");
            b.UseSetting("Commerce:NativeCart", nativeCart ? "true" : "false");
            b.UseSetting("Commerce:Checkout:NotifyEmail", "orders@beirutlights.test");
            if (governorates is not null) b.UseSetting("Commerce:Checkout:DeliveryGovernorates:0", governorates);
            b.UseEnvironment("Development");
            b.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(_mail));
        });
        _ = _factory.Server;
    }

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    // ------------------------------------------------------------------ guest checkout

    [Fact]
    public async Task Guest_places_an_order_and_everything_is_recorded()
    {
        await WithProductAsync(Beirut, p => p.StockQuantity = 10);
        var price = await PriceAsync(Beirut);
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}&quantity=2");

        var response = await PlaceAsync(client, GuestFields());
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.Matches(@"^/orders/BL-1\d{5}/?\?key=[0-9a-f]{32}&placed=1$", location);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var order = await db.Orders.Include(o => o.Items).Include(o => o.History).SingleAsync();
            Assert.Null(order.UserId);
            Assert.Equal("سلمى أحمد", order.CustomerName);
            Assert.Equal("+962791234567", order.Phone);
            Assert.Equal(Amman, order.Governorate);
            Assert.Equal(OrderStatus.Pending, order.Status);
            Assert.Equal(PaymentMethod.CashOnDelivery, order.PaymentMethod);
            Assert.Equal(price * 2, order.Subtotal);
            Assert.Equal(2.00m, order.ShippingFee);
            Assert.Equal(price * 2 + 2.00m, order.Total);
            var item = Assert.Single(order.Items);
            Assert.Equal((Beirut, 2, price), (item.ProductId, item.Quantity, item.UnitPrice));
            Assert.Contains("بيروت – 500 منديل", item.ProductName);
            Assert.Single(order.History);

            var product = await db.Products.FindAsync(Beirut);
            Assert.Equal(8, product!.StockQuantity);
            Assert.Equal(2, product.TotalSales);
            Assert.Empty(await db.CartItems.ToListAsync());
        }

        var page = await client.GetStringAsync(location);
        Assert.Contains("شكرًا لك! تم استلام طلبك", page);
        Assert.Contains("noindex", page);

        // Confirmation emails: customer and store.
        Assert.Contains(_mail.Sent, m => m.To == "salma@example.com" && m.Subject.Contains("BL-") && m.Body.Contains("بيروت – 500 منديل"));
        Assert.Contains(_mail.Sent, m => m.To == "orders@beirutlights.test" && m.Body.Contains("079 123 4567"));
    }

    [Fact]
    public async Task Order_pages_are_private()
    {
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        var location = (await PlaceAsync(client, GuestFields())).Headers.Location!.OriginalString;
        var number = Regex.Match(location, "BL-\\d+").Value;

        Assert.Equal(HttpStatusCode.OK, (await NewClient().GetAsync(location)).StatusCode);                   // the private link works anywhere
        Assert.Equal(HttpStatusCode.NotFound, (await NewClient().GetAsync($"/orders/{number}/")).StatusCode); // no key
        Assert.Equal(HttpStatusCode.NotFound, (await NewClient().GetAsync($"/orders/{number}/?key={Guid.NewGuid():N}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await NewClient().GetAsync($"/orders/{number}/?key=not-a-guid")).StatusCode);
    }

    [Fact]
    public async Task A_changed_total_must_be_confirmed_before_the_order_is_placed()
    {
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        var page = await client.GetStringAsync("/checkout/");      // customer sees the old total
        await WithProductAsync(Beirut, p => p.SalePrice = p.RegularPrice - 1m);

        var first = await client.PostAsync("/checkout/", Form([.. Hidden(page, Amman), .. GuestFields()]));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var html = await first.Content.ReadAsStringAsync();
        Assert.Contains("تغيّر إجمالي الطلب", html);
        Assert.Equal(0, await CountOrdersAsync());

        var second = await client.PostAsync("/checkout/", Form([.. Hidden(html), .. GuestFields()]));
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        Assert.Equal(1, await CountOrdersAsync());
    }

    [Fact]
    public async Task The_last_pack_cannot_be_sold_twice()
    {
        await WithProductAsync(Beirut, p => p.StockQuantity = 1);
        var a = NewClient();
        var b = NewClient();
        await a.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        await b.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        var pageB = await b.GetStringAsync("/checkout/");

        Assert.Equal(HttpStatusCode.Redirect, (await PlaceAsync(a, GuestFields())).StatusCode);
        var second = await b.PostAsync("/checkout/", Form([.. Hidden(pageB, Amman), .. GuestFields("second@example.com")]));

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(1, await CountOrdersAsync());
        await using var scope = _factory.Services.CreateAsyncScope();
        Assert.Equal(0, (await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Products.FindAsync(Beirut))!.StockQuantity);
    }

    [Fact]
    public async Task A_single_use_coupon_works_once()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            db.Coupons.Add(new Coupon { Code = "ONCE", Type = CouponType.FixedAmount, Amount = 1, UsageLimit = 1 });
            await db.SaveChangesAsync();
        }
        var a = NewClient();
        var b = NewClient();
        foreach (var c in new[] { a, b })
        {
            await c.GetAsync($"/cart/add/?add-to-cart={Beirut}");
            var token = Token(await c.GetStringAsync("/cart/"));
            await c.PostAsync("/cart/coupon/", Form([("__RequestVerificationToken", token), ("code", "ONCE")]));
        }
        var pageB = await b.GetStringAsync("/checkout/");

        Assert.Equal(HttpStatusCode.Redirect, (await PlaceAsync(a, GuestFields())).StatusCode);
        var second = await b.PostAsync("/checkout/", Form([.. Hidden(pageB, Amman), .. GuestFields("b@example.com")]));
        Assert.Contains("تم استخدام رمز الخصم بالحد الأقصى", await second.Content.ReadAsStringAsync());
        Assert.Equal(1, await CountOrdersAsync());

        await using var check = _factory.Services.CreateAsyncScope();
        var coupon = await check.ServiceProvider.GetRequiredService<StoreDbContext>().Coupons.SingleAsync();
        Assert.Equal(1, coupon.UsedCount);
        Assert.Equal(1m, (await check.ServiceProvider.GetRequiredService<StoreDbContext>().Orders.SingleAsync()).Discount);
    }

    [Fact]
    public async Task Invalid_details_are_rejected_without_placing_an_order()
    {
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        var page = await client.GetStringAsync("/checkout/");

        var response = await client.PostAsync("/checkout/", Form([.. Hidden(page),
            ("FullName", ""), ("Email", "not-an-email"), ("Phone", "123"), ("Governorate", "دمشق"), ("City", ""), ("Street", ""), ("PaymentMethod", "card")]));
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var message in new[] { "أدخل اسمك", "البريد الإلكتروني غير صالح", "أدخل رقم هاتف أردني صحيح", "اختر محافظة التوصيل", "أدخل المدينة", "أدخل اسم الشارع", "اختر طريقة الدفع" })
            Assert.Contains(message, html);
        Assert.Equal(0, await CountOrdersAsync());
    }

    [Fact]
    public async Task Only_configured_governorates_are_deliverable()
    {
        using var ammanOnly = new CheckoutTests(nativeCart: true, governorates: Amman);
        var client = ammanOnly.NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        var response = await ammanOnly.PlaceAsync(client, GuestFields(governorate: "إربد"));
        Assert.Contains("اختر محافظة التوصيل", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, await ammanOnly.CountOrdersAsync());
    }

    [Fact]
    public async Task Double_submission_creates_one_order()
    {
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        var page = await client.GetStringAsync("/checkout/");
        var form = (IEnumerable<(string, string)>)[.. Hidden(page, Amman), .. GuestFields()];

        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/checkout/", Form([.. form]))).StatusCode);
        var again = await client.PostAsync("/checkout/", Form([.. form]));
        Assert.Equal("/cart", again.Headers.Location!.OriginalString.TrimEnd('/')); // cart is empty now
        Assert.Equal(1, await CountOrdersAsync());
    }

    // ------------------------------------------------------------------ signed-in checkout

    [Fact]
    public async Task Signed_in_customers_check_out_with_a_saved_address_and_can_save_new_ones()
    {
        var client = NewClient();
        await RegisterAsync(client, "member@example.com");
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");

        // New address, saved to the account.
        Assert.Equal(HttpStatusCode.Redirect, (await PlaceAsync(client, GuestFields("member@example.com").Append(("SaveAddress", "true")).ToArray())).StatusCode);
        int addressId;
        string userId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var address = await db.Addresses.SingleAsync();
            Assert.True(address.IsDefault);
            addressId = address.Id;
            userId = address.UserId;
            Assert.Equal(userId, (await db.Orders.SingleAsync()).UserId);
        }

        // Second order with the saved address: the checkout page pre-selects it.
        await client.GetAsync($"/cart/add/?add-to-cart={Freez}");
        var page = await client.GetStringAsync("/checkout/");
        Assert.Matches($"name=\"AddressId\" value=\"{addressId}\"[^>]*checked", page);
        var response = await client.PostAsync("/checkout/", Form([.. Hidden(page),
            ("FullName", "عضو"), ("Email", "member@example.com"), ("Phone", "0781234567"), ("AddressId", addressId.ToString()), ("PaymentMethod", "cod")]));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        // The owner sees their order without the private key; someone else's address id is refused.
        var number = Regex.Match(response.Headers.Location!.OriginalString, "BL-\\d+").Value;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/orders/{number}/")).StatusCode);

        var stranger = NewClient();
        await RegisterAsync(stranger, "stranger@example.com");
        await stranger.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/orders/{number}/")).StatusCode);
        var strangerPage = await stranger.GetStringAsync("/checkout/");
        var hijack = await stranger.PostAsync("/checkout/", Form([.. Hidden(strangerPage),
            ("FullName", "غريب"), ("Email", "stranger@example.com"), ("Phone", "0791234567"), ("AddressId", addressId.ToString()), ("PaymentMethod", "cod")]));
        Assert.Contains("اختر عنوانًا من عناوينك", await hijack.Content.ReadAsStringAsync());
        Assert.Equal(2, await CountOrdersAsync());
    }

    [Fact]
    public async Task Checkout_is_unavailable_while_the_native_cart_is_off()
    {
        using var off = new CheckoutTests(nativeCart: false, governorates: null);
        Assert.Equal(HttpStatusCode.NotFound, (await off.NewClient().GetAsync("/checkout/")).StatusCode);
    }

    // ------------------------------------------------------------------ helpers

    private static (string, string)[] GuestFields(string email = "salma@example.com", string governorate = Amman) =>
    [
        ("FullName", "سلمى أحمد"), ("Email", email), ("Phone", "079 123 4567"),
        ("AddressId", ""), ("Governorate", governorate), ("City", "خلدا"), ("Street", "شارع وصفي التل"), ("Building", "12"),
        ("PaymentMethod", "cod"), ("Note", "بعد الساعة 5")
    ];

    /// <summary>Loads the checkout page (as a browser would) and submits it with the given fields.</summary>
    private async Task<HttpResponseMessage> PlaceAsync(HttpClient client, (string Key, string Value)[] fields)
    {
        var page = await client.GetStringAsync("/checkout/");
        var typedGovernorate = fields.FirstOrDefault(f => f.Key == "Governorate").Value;
        var newAddress = fields.Any(f => f.Key == "AddressId" && f.Value == "");
        return await client.PostAsync("/checkout/", Form([.. Hidden(page, newAddress ? typedGovernorate : null), .. fields]));
    }

    /// <summary>
    /// The page's hidden fields: antiforgery token and the total the customer was shown. When the customer picks a
    /// governorate on the page, checkout.js recomputes that total from the page's data attributes; this does the same.
    /// </summary>
    private static (string, string)[] Hidden(string html, string? governorate = null)
    {
        var total = TotalPattern().Match(html);
        Assert.True(total.Success, "No ExpectedTotal on the page.");
        var expected = total.Groups[1].Value;
        if (governorate is not null)
        {
            string Data(string name) => WebUtility.HtmlDecode(Regex.Match(html, $"data-{name}=\"([^\"]*)\"").Groups[1].Value);
            var fees = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, decimal>>(Data("fees"))!;
            var afterDiscount = decimal.Parse(Data("after-discount"), System.Globalization.CultureInfo.InvariantCulture);
            var threshold = Data("threshold");
            var free = Data("free-coupon") == "1" || (threshold != "" && afterDiscount >= decimal.Parse(threshold, System.Globalization.CultureInfo.InvariantCulture));
            var fee = free ? 0m : fees.TryGetValue(governorate, out var f) ? f : decimal.Parse(Data("default-fee"), System.Globalization.CultureInfo.InvariantCulture);
            expected = (afterDiscount + fee).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        }
        return [("__RequestVerificationToken", Token(html)), ("ExpectedTotal", expected)];
    }

    private async Task<int> CountOrdersAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Orders.CountAsync();
    }

    private async Task<decimal> PriceAsync(int productId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Products.FindAsync(productId))!.EffectivePrice;
    }

    private async Task WithProductAsync(int productId, Action<ProductEntity> change)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        change((await db.Products.FindAsync(productId))!);
        await db.SaveChangesAsync();
    }

    private static async Task RegisterAsync(HttpClient client, string email)
    {
        var token = Token(await client.GetStringAsync("/account/register/"));
        var response = await client.PostAsync("/account/register/", Form([
            ("__RequestVerificationToken", token), ("FullName", "عضو"), ("Email", email), ("Phone", "0781234567"),
            ("Password", "Tissues2026"), ("ConfirmPassword", "Tissues2026")]));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static FormUrlEncodedContent Form((string Key, string Value)[] fields) =>
        new(fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)));

    private static string Token(string html) => TokenPattern().Match(html) is { Success: true } m
        ? WebUtility.HtmlDecode(m.Groups[1].Value)
        : throw new InvalidOperationException("No antiforgery token on the page.");

    [GeneratedRegex("""name="__RequestVerificationToken"[^>]*value="([^"]+)" """)]
    private static partial Regex TokenPattern();

    [GeneratedRegex("""name="ExpectedTotal" value="([^"]*)" """)]
    private static partial Regex TotalPattern();

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
            try { File.Delete(_dbPath + suffix); } catch (IOException) { }
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = [];
        public bool CanSend => true;
        public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
        {
            lock (Sent) Sent.Add((to, subject, htmlBody));
            return Task.CompletedTask;
        }
    }
}
