using System.Net;
using System.Text.RegularExpressions;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BeirutLights.Web.Tests;

/// <summary>The native cart end to end (real pipeline, throwaway SQLite database).</summary>
public sealed partial class CartTests : IDisposable
{
    private const int Beirut = 1210;   // بيروت – 500 منديل
    private const int Freez = 510;     // فريز – 500 منديل
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"beirutlights-cart-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public CartTests() : this(nativeCart: true) { }

    private CartTests(bool nativeCart)
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Store", $"Data Source={_dbPath}");
            b.UseSetting("Database:Provider", "Sqlite"); // never the developer's PostgreSQL
            b.UseSetting("Store:UseSnapshotOnly", "true");
            b.UseSetting("Analytics:FacebookPixelId", "");
            b.UseSetting("RateLimits:AuthPerMinute", "1000");
            b.UseSetting("Commerce:NativeCart", nativeCart ? "true" : "false");
            b.UseSetting("Commerce:Shipping:FreeShippingThreshold", "30");
            b.UseEnvironment("Development");
        });
        _ = _factory.Server;
    }

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    // ------------------------------------------------------------------ adding & changing lines

    [Fact]
    public async Task Add_link_puts_the_product_in_the_cart_with_its_live_price()
    {
        var client = NewClient();
        var add = await client.GetAsync($"/cart/add/?add-to-cart={Beirut}&quantity=2");
        Assert.Equal(HttpStatusCode.Redirect, add.StatusCode);
        Assert.Equal("/cart", add.Headers.Location!.OriginalString.TrimEnd('/'));
        Assert.Contains(add.Headers.GetValues("Set-Cookie"), c => c.StartsWith("bl.cart=") && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));

        var price = await PriceAsync(Beirut);
        var html = await client.GetStringAsync("/cart/");
        Assert.Contains("بيروت – 500 منديل", html);
        Assert.Contains("value=\"2\"", html);
        Assert.Contains($"د.ا {price * 2:0.00}", html);
        Assert.Contains("noindex", html);

        // Header badge on every page
        Assert.Matches("class=\"cart-badge\"[^>]*>2<", await client.GetStringAsync("/shop/"));
    }

    [Fact]
    public async Task Adding_again_sums_quantities_and_updates_and_removals_apply()
    {
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}&quantity=2");
        await client.GetAsync($"/cart/add/?add-to-cart={Freez}");
        Assert.Equal(new[] { (Beirut, 3), (Freez, 1) }, await LinesAsync());

        await PostAsync(client, "/cart/update/", ("productId", Beirut.ToString()), ("quantity", "5"));
        await PostAsync(client, "/cart/remove/", ("productId", Freez.ToString()));
        Assert.Equal(new[] { (Beirut, 5) }, await LinesAsync());

        await PostAsync(client, "/cart/update/", ("productId", Beirut.ToString()), ("quantity", "0"));
        Assert.Contains("سلتك فارغة", await client.GetStringAsync("/cart/"));
    }

    [Fact]
    public async Task Quantities_are_capped_at_stock_and_unsellable_products_are_refused()
    {
        await WithProductAsync(Beirut, p => p.StockQuantity = 3);
        await WithProductAsync(Freez, p => p.StockStatus = StockStatus.OutOfStock);
        var client = NewClient();

        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}&quantity=5");
        Assert.Contains("أضفنا الحد الأقصى المتاح", await client.GetStringAsync("/cart/"));
        Assert.Equal(new[] { (Beirut, 3) }, await LinesAsync());

        await client.GetAsync($"/cart/add/?add-to-cart={Freez}");
        Assert.Contains("غير متوفر حاليًا", await client.GetStringAsync("/cart/"));
        Assert.Equal(new[] { (Beirut, 3) }, await LinesAsync());

        await client.GetAsync("/cart/add/?add-to-cart=999999");
        Assert.Contains("هذا المنتج غير موجود", await client.GetStringAsync("/cart/"));
    }

    [Fact]
    public async Task Products_withdrawn_after_adding_are_removed_with_a_notice()
    {
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        await client.GetAsync($"/cart/add/?add-to-cart={Freez}");
        await WithProductAsync(Freez, p => p.IsPublished = false);

        var html = await client.GetStringAsync("/cart/");
        Assert.Contains("تمت إزالة منتج لم يعد متاحًا", html);
        Assert.Equal(new[] { (Beirut, 1) }, await LinesAsync());
    }

    // ------------------------------------------------------------------ coupons & delivery

    [Fact]
    public async Task Coupons_apply_their_rules()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            db.Coupons.AddRange(
                new Coupon { Code = "SAVE10", Type = CouponType.Percent, Amount = 10 },
                new Coupon { Code = "BIG", Type = CouponType.FixedAmount, Amount = 5, MinimumSubtotal = 100 },
                new Coupon { Code = "OLD", Type = CouponType.Percent, Amount = 50, ExpiresAt = DateTime.UtcNow.AddDays(-1) },
                new Coupon { Code = "OFF", Type = CouponType.Percent, Amount = 50, IsActive = false },
                new Coupon { Code = "SHIPFREE", Type = CouponType.FreeShipping });
            await db.SaveChangesAsync();
        }
        var price = await PriceAsync(Beirut);
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}&quantity=2");

        foreach (var (code, message) in new[] { ("OLD", "انتهت صلاحية رمز الخصم"), ("OFF", "رمز الخصم غير صالح"), ("NOPE", "رمز الخصم غير صالح"), ("BIG", "يتطلب رمز الخصم مشتريات بقيمة 100.00") })
        {
            await PostAsync(client, "/cart/coupon/", ("code", code));
            Assert.Contains(message, await client.GetStringAsync("/cart/"));
        }

        await PostAsync(client, "/cart/coupon/", ("code", " save10 ")); // any case, trimmed
        var html = await client.GetStringAsync("/cart/?governorate=%D8%A5%D8%B1%D8%A8%D8%AF"); // إربد: default fee 3.00
        var subtotal = price * 2;
        var discount = Math.Round(subtotal * 0.10m, 2, MidpointRounding.AwayFromZero);
        Assert.Contains($"− د.ا {discount:0.00}", html);
        Assert.Contains($"د.ا {subtotal - discount + 3.00m:0.00}", html);

        await PostAsync(client, "/cart/coupon/remove/");
        await PostAsync(client, "/cart/coupon/", ("code", "SHIPFREE"));
        Assert.Contains("مجاني", await client.GetStringAsync("/cart/?governorate=%D8%A5%D8%B1%D8%A8%D8%AF"));
    }

    [Fact]
    public async Task Delivery_fee_follows_the_governorate_and_the_free_delivery_threshold()
    {
        var price = await PriceAsync(Beirut);
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}");

        var noGov = await client.GetStringAsync("/cart/");
        Assert.Contains("اختر المحافظة", noGov);

        var amman = await client.GetStringAsync("/cart/?governorate=%D8%B9%D9%85%D9%91%D8%A7%D9%86"); // عمّان: 2.00
        Assert.Contains($"د.ا {price + 2.00m:0.00}", amman);
        Assert.Contains("(تقديري)", amman); // placeholder fees are labelled as estimates
        Assert.Contains("لتحصل على توصيل مجاني", amman);

        var quantity = (int)Math.Ceiling(30m / price);
        await PostAsync(client, "/cart/update/", ("productId", Beirut.ToString()), ("quantity", quantity.ToString()));
        Assert.Contains("مجاني", await client.GetStringAsync("/cart/?governorate=%D8%B9%D9%85%D9%91%D8%A7%D9%86"));

        Assert.Contains("اختر المحافظة", await client.GetStringAsync("/cart/?governorate=Narnia")); // unknown → ignored
    }

    [Theory]
    [InlineData(CouponType.Percent, 15, 33.33, 5.00)]      // 4.9995 rounds half away from zero
    [InlineData(CouponType.Percent, 150, 20, 20)]          // never more than 100 %
    [InlineData(CouponType.FixedAmount, 50, 20, 20)]       // never more than the subtotal
    [InlineData(CouponType.FreeShipping, 0, 20, 0)]
    public void Coupon_discounts_are_bounded_and_rounded(CouponType type, decimal amount, decimal subtotal, decimal expected) =>
        Assert.Equal(expected, CartService.EvaluateCoupon(new Coupon { Code = "X", Type = type, Amount = amount }, subtotal, DateTime.UtcNow).Discount);

    // ------------------------------------------------------------------ isolation, accounts, cleanup

    [Fact]
    public async Task Carts_are_private_to_each_visitor()
    {
        var a = NewClient();
        await a.GetAsync($"/cart/add/?add-to-cart={Beirut}");

        Assert.Contains("سلتك فارغة", await NewClient().GetStringAsync("/cart/"));

        var forged = NewClient();
        forged.DefaultRequestHeaders.Add("Cookie", $"bl.cart={Guid.NewGuid():N}");
        Assert.Contains("سلتك فارغة", await forged.GetStringAsync("/cart/"));
    }

    [Fact]
    public async Task Signing_up_or_in_keeps_what_was_added_as_a_guest()
    {
        var client = NewClient();
        await client.GetAsync($"/cart/add/?add-to-cart={Beirut}&quantity=2");
        await RegisterAsync(client, "cart@example.com");
        Assert.Contains("بيروت – 500 منديل", await client.GetStringAsync("/cart/"));

        // Another device: guest cart merges into the account's cart on sign-in.
        var other = NewClient();
        await other.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        await other.GetAsync($"/cart/add/?add-to-cart={Freez}");
        var token = Token(await other.GetStringAsync("/account/login/"));
        await other.PostAsync("/account/login/", Form(("__RequestVerificationToken", token), ("Email", "cart@example.com"), ("Password", "Tissues2026"), ("RememberMe", "false")));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        var carts = await db.Carts.Include(c => c.Items).ToListAsync();
        var mine = Assert.Single(carts);
        Assert.NotNull(mine.UserId);
        Assert.Equal(new[] { (Beirut, 3), (Freez, 1) }, mine.Items.OrderBy(i => i.Id).Select(i => (i.ProductId, i.Quantity)));
    }

    [Fact]
    public async Task Cleanup_removes_only_stale_guest_carts()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        var old = DateTime.UtcNow.AddDays(-40);
        db.Carts.AddRange(
            new Cart { UpdatedAt = old },
            new Cart { UpdatedAt = DateTime.UtcNow },
            new Cart { UserId = "someone", UpdatedAt = old });
        await db.SaveChangesAsync();

        Assert.Equal(1, await CartCleanupService.DeleteStaleAsync(db, DateTime.UtcNow));
        Assert.Equal(2, await db.Carts.CountAsync());
    }

    [Fact]
    public async Task With_the_native_cart_off_buttons_still_go_to_woocommerce()
    {
        using var woo = new CartTests(nativeCart: false);
        var html = await woo.NewClient().GetStringAsync("/shop/");
        Assert.Contains("https://beirutlights.com/cart/?add-to-cart=", html);
        Assert.DoesNotContain("/cart/add/", html);
        Assert.DoesNotContain("cart-badge", html);
    }

    // ------------------------------------------------------------------ helpers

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

    private async Task<(int, int)[]> LinesAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<StoreDbContext>().CartItems
            .OrderBy(i => i.Id).Select(i => new ValueTuple<int, int>(i.ProductId, i.Quantity)).ToArrayAsync();
    }

    private static async Task RegisterAsync(HttpClient client, string email)
    {
        var token = Token(await client.GetStringAsync("/account/register/"));
        var response = await client.PostAsync("/account/register/", Form(
            ("__RequestVerificationToken", token), ("FullName", "زبون"), ("Email", email), ("Phone", "0791234567"),
            ("Password", "Tissues2026"), ("ConfirmPassword", "Tissues2026")));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    /// <summary>Posts a cart form with the antiforgery token taken from the cart page.</summary>
    private static async Task PostAsync(HttpClient client, string url, params (string, string)[] fields)
    {
        var token = Token(await client.GetStringAsync("/cart/"));
        var response = await client.PostAsync(url, Form([("__RequestVerificationToken", token), .. fields]));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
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
}
