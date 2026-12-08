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

/// <summary>Customer dashboard: order history, cancel/reorder, notifications and the wishlist.</summary>
public sealed partial class DashboardTests : IDisposable
{
    private const int Beirut = 1210;
    private const int Freez = 510;
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"beirutlights-dash-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly List<(string To, string Subject)> _mail = [];

    public DashboardTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Store", $"Data Source={_dbPath}");
            b.UseSetting("Database:Provider", "Sqlite"); // never the developer's PostgreSQL
            b.UseSetting("Store:UseSnapshotOnly", "true");
            b.UseSetting("Analytics:FacebookPixelId", "");
            b.UseSetting("RateLimits:AuthPerMinute", "1000");
            b.UseSetting("Commerce:NativeCart", "true");
            b.UseEnvironment("Development");
            b.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(new Capture(_mail)));
        });
        _ = _factory.Server;
    }

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    // ------------------------------------------------------------------ orders & notifications

    [Fact]
    public async Task Orders_appear_in_the_account_with_a_notification()
    {
        var client = await MemberAsync("history@example.com");
        var number = await OrderAsync(client, (Beirut, 2));

        var list = await client.GetStringAsync("/account/orders/");
        Assert.Contains(number, list);
        Assert.Contains("تم استلام الطلب", list);
        Assert.Contains(number, await client.GetStringAsync("/account/"));

        Assert.Matches("class=\"acc-count\"[^>]*>1<", await client.GetStringAsync("/account/")); // unread badge
        var inbox = await client.GetStringAsync("/account/notifications/");
        Assert.Contains($"تم استلام الطلب · {number}", inbox);
        Assert.DoesNotContain("class=\"acc-count\"", await client.GetStringAsync("/account/")); // opened → read
    }

    [Fact]
    public async Task Cancelling_a_pending_order_restocks_it_and_returns_the_coupon_use()
    {
        await WithProductAsync(Beirut, p => p.StockQuantity = 10);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            db.Coupons.Add(new Coupon { Code = "ONE", Type = CouponType.FixedAmount, Amount = 1, UsageLimit = 1 });
            await db.SaveChangesAsync();
        }
        var client = await MemberAsync("cancel@example.com");
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}&quantity=3");
        await PostAsync(client, "/cart/", "/cart/coupon/", ("code", "ONE"));
        var number = await PlaceAsync(client);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            Assert.Equal(7, (await db.Products.FindAsync(Beirut))!.StockQuantity);
            Assert.Equal(1, (await db.Coupons.SingleAsync()).UsedCount);
        }

        var cancel = await PostAsync(client, $"/orders/{number}/", $"/account/orders/{number}/cancel/");
        Assert.Equal(HttpStatusCode.Redirect, cancel.StatusCode);
        var page = await client.GetStringAsync($"/orders/{number}/");
        Assert.Contains($"تم إلغاء الطلب {number}", page);
        Assert.Contains("ألغاه العميل", page);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var order = await db.Orders.Include(o => o.History).SingleAsync();
            Assert.Equal(OrderStatus.Cancelled, order.Status);
            Assert.Equal(2, order.History.Count);
            Assert.Equal(10, (await db.Products.FindAsync(Beirut))!.StockQuantity);
            Assert.Equal(0, (await db.Coupons.SingleAsync()).UsedCount);
            Assert.Equal(2, await db.Notifications.CountAsync());
        }
        Assert.Contains(_mail, m => m.Subject.StartsWith("تم إلغاء الطلب") && m.To == "cancel@example.com");

        // Cancelling twice changes nothing.
        await PostAsync(client, $"/orders/{number}/", $"/account/orders/{number}/cancel/");
        await using var check = _factory.Services.CreateAsyncScope();
        Assert.Equal(10, (await check.ServiceProvider.GetRequiredService<StoreDbContext>().Products.FindAsync(Beirut))!.StockQuantity);
    }

    [Fact]
    public async Task Confirmed_orders_cannot_be_cancelled_by_the_customer_and_status_rules_hold()
    {
        var client = await MemberAsync("rules@example.com");
        var number = await OrderAsync(client, (Beirut, 1));
        int orderId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            orderId = (await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Orders.SingleAsync()).Id;
            Assert.NotNull(await orders.ChangeStatusAsync(orderId, OrderStatus.Delivered, null)); // can't skip to delivered
            Assert.Null(await orders.ChangeStatusAsync(orderId, OrderStatus.Confirmed, null));
        }
        Assert.Contains(_mail, m => m.Subject.StartsWith("تم تأكيد الطلب"));

        Assert.DoesNotContain("إلغاء الطلب</button>", await client.GetStringAsync($"/orders/{number}/"));
        await PostAsync(client, "/account/orders/", $"/account/orders/{number}/cancel/");
        Assert.Contains("لا يمكن إلغاء الطلب بعد تأكيده", await client.GetStringAsync($"/orders/{number}/"));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            Assert.Null(await orders.ChangeStatusAsync(orderId, OrderStatus.Shipped, "مع شركة التوصيل"));
            Assert.Null(await orders.ChangeStatusAsync(orderId, OrderStatus.Delivered, null));
            Assert.NotNull(await orders.ChangeStatusAsync(orderId, OrderStatus.Cancelled, null)); // delivered is final
        }
        var page = await client.GetStringAsync($"/orders/{number}/");
        Assert.Contains("مع شركة التوصيل", page);
        Assert.Equal(5, Regex.Matches(page, "class=\"is-done\"").Count); // delivered: every step of the tracker is done
    }

    [Fact]
    public async Task Customers_cannot_touch_each_others_orders()
    {
        var owner = await MemberAsync("owner@example.com");
        var number = await OrderAsync(owner, (Beirut, 1));
        var other = await MemberAsync("other@example.com");

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/orders/{number}/")).StatusCode);
        Assert.DoesNotContain(number, await other.GetStringAsync("/account/orders/"));
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(other, "/account/orders/", $"/account/orders/{number}/cancel/")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(other, "/account/orders/", $"/account/orders/{number}/reorder/")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await NewClient().GetAsync("/account/orders/")).StatusCode); // guests → sign in
    }

    [Fact]
    public async Task Reorder_fills_the_cart_and_skips_what_is_no_longer_sold()
    {
        var client = await MemberAsync("again@example.com");
        var number = await OrderAsync(client, (Beirut, 2), (Freez, 1));
        await WithProductAsync(Freez, p => p.StockStatus = StockStatus.OutOfStock);

        var response = await PostAsync(client, $"/orders/{number}/", $"/account/orders/{number}/reorder/");
        Assert.Equal("/cart", response.Headers.Location!.OriginalString.TrimEnd('/'));
        var cart = await client.GetStringAsync("/cart/");
        Assert.Contains("غير متوفر حاليًا: فريز", cart);
        await using var scope = _factory.Services.CreateAsyncScope();
        var items = await scope.ServiceProvider.GetRequiredService<StoreDbContext>().CartItems.ToListAsync();
        Assert.Equal((Beirut, 2), (Assert.Single(items).ProductId, items[0].Quantity));
    }

    // ------------------------------------------------------------------ wishlist

    [Fact]
    public async Task Guests_are_asked_to_sign_in_and_members_can_toggle_favourites()
    {
        var shop = await NewClient().GetStringAsync("/shop/");
        Assert.Contains("/account/login/?returnUrl=%2Fshop%2F", shop);

        var client = await MemberAsync("fav@example.com");
        var toggle = await PostAsync(client, "/shop/", "/account/wishlist/toggle/", ("productId", Beirut.ToString()), ("returnUrl", "/shop/"));
        Assert.Equal("/shop/", toggle.Headers.Location!.OriginalString);
        Assert.Contains("aria-pressed=\"true\"", await client.GetStringAsync("/shop/"));
        Assert.Contains("بيروت – 500 منديل", await client.GetStringAsync("/account/wishlist/"));

        // Withdrawn products drop out of the list; a second toggle removes; external return URLs are ignored.
        await PostAsync(client, "/shop/", "/account/wishlist/toggle/", ("productId", Freez.ToString()), ("returnUrl", "/shop/"));
        await WithProductAsync(Freez, p => p.IsPublished = false);
        Assert.DoesNotContain("فريز – 500 منديل", await client.GetStringAsync("/account/wishlist/"));
        var remove = await PostAsync(client, "/shop/", "/account/wishlist/toggle/", ("productId", Beirut.ToString()), ("returnUrl", "https://evil.example/"));
        Assert.Equal("/account/wishlist", remove.Headers.Location!.OriginalString.TrimEnd('/'));
        Assert.Contains("لا توجد منتجات في المفضلة", await client.GetStringAsync("/account/wishlist/"));

        // Another member's list is separate.
        var other = await MemberAsync("fav2@example.com");
        Assert.Contains("لا توجد منتجات في المفضلة", await other.GetStringAsync("/account/wishlist/"));
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A signed-in customer with a default address in Amman.</summary>
    private async Task<HttpClient> MemberAsync(string email)
    {
        var client = NewClient();
        var token = Token(await client.GetStringAsync("/account/register/"));
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/account/register/", Form(
            ("__RequestVerificationToken", token), ("FullName", "زبون"), ("Email", email), ("Phone", "0791234567"),
            ("Password", "Tissues2026"), ("ConfirmPassword", "Tissues2026")))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostAsync(client, "/account/addresses/new/", "/account/addresses/new/",
            ("Label", "المنزل"), ("RecipientName", "زبون"), ("Phone", "0791234567"), ("Governorate", "عمّان"),
            ("City", "خلدا"), ("Street", "شارع"), ("IsDefault", "true"))).StatusCode);
        return client;
    }

    private async Task<string> OrderAsync(HttpClient client, params (int Product, int Quantity)[] lines)
    {
        foreach (var (product, quantity) in lines) await client.GetAsync($"/cart/add/?add-to-cart={product}&quantity={quantity}");
        return await PlaceAsync(client);
    }

    /// <summary>Checks out with the pre-selected default address (the page's total already includes delivery).</summary>
    private static async Task<string> PlaceAsync(HttpClient client)
    {
        var page = await client.GetStringAsync("/checkout/");
        var addressId = Regex.Match(page, "name=\"AddressId\" value=\"(\\d+)\"").Groups[1].Value;
        var total = Regex.Match(page, "name=\"ExpectedTotal\" value=\"([^\"]*)\"").Groups[1].Value;
        var email = Regex.Match(page, "name=\"Email\" value=\"([^\"]*)\"").Groups[1].Value; // pre-filled from the account
        var response = await client.PostAsync("/checkout/", Form(
            ("__RequestVerificationToken", Token(page)), ("ExpectedTotal", total), ("FullName", "زبون"),
            ("Email", email), ("Phone", "0791234567"), ("AddressId", addressId), ("PaymentMethod", "cod")));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return Regex.Match(response.Headers.Location!.OriginalString, "BL-\\d+").Value;
    }

    private async Task WithProductAsync(int productId, Action<ProductEntity> change)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        change((await db.Products.FindAsync(productId))!);
        await db.SaveChangesAsync();
        Microsoft.Extensions.Caching.Memory.IMemoryCache cache = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
        DbCatalogService.Invalidate(cache);
    }

    /// <summary>GETs <paramref name="tokenPage"/> for the antiforgery token, then posts the form to <paramref name="url"/>.</summary>
    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string tokenPage, string url, params (string, string)[] fields)
    {
        var token = Token(await client.GetStringAsync(tokenPage));
        return await client.PostAsync(url, Form([("__RequestVerificationToken", token), .. fields]));
    }

    private static FormUrlEncodedContent Form(params (string Key, string Value)[] fields) =>
        new(fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)));

    private static string Token(string html) => TokenPattern().Match(html) is { Success: true } m
        ? WebUtility.HtmlDecode(m.Groups[1].Value)
        : throw new InvalidOperationException("No antiforgery token on the page.");

    [GeneratedRegex("""name="__RequestVerificationToken"[^>]*value="([^"]+)" """)]
    private static partial Regex TokenPattern();

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
            try { File.Delete(_dbPath + suffix); } catch (IOException) { }
    }

    private sealed class Capture(List<(string To, string Subject)> sent) : IEmailSender
    {
        public bool CanSend => true;
        public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
        {
            lock (sent) sent.Add((to, subject));
            return Task.CompletedTask;
        }
    }
}
