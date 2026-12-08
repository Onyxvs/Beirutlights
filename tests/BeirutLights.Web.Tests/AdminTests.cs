using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using BeirutLights.Web.Areas.Admin.Controllers;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BeirutLights.Web.Tests;

/// <summary>The admin: role-based access, order handling, catalog, coupons, settings, staff, exports.</summary>
public sealed partial class AdminTests : IDisposable
{
    private const int Beirut = 1210;
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"beirutlights-admin-{Guid.NewGuid():N}");
    private readonly WebApplicationFactory<Program> _factory;

    public AdminTests()
    {
        Directory.CreateDirectory(_root);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Store", $"Data Source={Path.Combine(_root, "store.db")}");
            b.UseSetting("Database:Provider", "Sqlite"); // never the developer's PostgreSQL
            b.UseSetting("Store:UseSnapshotOnly", "true");
            b.UseSetting("Analytics:FacebookPixelId", "");
            b.UseSetting("RateLimits:AuthPerMinute", "1000");
            b.UseSetting("Commerce:NativeCart", "true");
            b.UseSetting("Storage:UploadsPath", Path.Combine(_root, "uploads"));
            b.UseEnvironment("Development");
        });
        _ = _factory.Server;
    }

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    // ------------------------------------------------------------------ access

    [Fact]
    public async Task Each_role_sees_only_its_part_of_the_admin()
    {
        Assert.StartsWith("http://localhost/account/login/", (await NewClient().GetAsync("/admin/")).Headers.Location!.ToString());

        var customer = await SignUpAsync("customer@example.com");
        Assert.Contains("/account/access-denied/", (await customer.GetAsync("/admin/")).Headers.Location!.ToString());

        var support = await StaffAsync("support@example.com", StaffRoles.Support);
        Assert.Equal(HttpStatusCode.OK, (await support.GetAsync("/admin/orders/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await support.GetAsync("/admin/customers/")).StatusCode);
        foreach (var denied in new[] { "/admin/products/", "/admin/coupons/", "/admin/settings/", "/admin/staff/" })
            Assert.Contains("/account/access-denied/", (await support.GetAsync(denied)).Headers.Location!.ToString());

        var manager = await StaffAsync("manager@example.com", StaffRoles.Manager);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync("/admin/products/")).StatusCode);
        Assert.Contains("/account/access-denied/", (await manager.GetAsync("/admin/settings/")).Headers.Location!.ToString());

        var admin = await StaffAsync("admin@example.com", StaffRoles.Admin);
        foreach (var page in new[] { "/admin/", "/admin/orders/", "/admin/products/", "/admin/products/new/", "/admin/categories/", "/admin/categories/new/",
                     "/admin/customers/", "/admin/coupons/", "/admin/coupons/new/", "/admin/settings/", "/admin/staff/", "/admin/audit/", $"/admin/products/{Beirut}/" })
        {
            var response = await admin.GetAsync(page);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{page}: {response.StatusCode}");
            Assert.Equal("noindex, nofollow", response.Headers.GetValues("X-Robots-Tag").Single());
        }
    }

    // ------------------------------------------------------------------ orders

    [Fact]
    public async Task Staff_move_orders_through_their_statuses_and_the_customer_is_told()
    {
        var customer = await SignUpAsync("buyer@example.com", withAddress: true);
        await customer.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        var number = await PlaceAsync(customer);
        var orderId = await ScalarAsync(db => db.Orders.Select(o => o.Id).SingleAsync());

        var support = await StaffAsync("desk@example.com", StaffRoles.Support);
        Assert.Contains(number, await support.GetStringAsync("/admin/orders/?status=Pending"));
        var detail = await support.GetStringAsync($"/admin/orders/{orderId}/");
        Assert.Contains("buyer@example.com", detail);

        var response = await PostAsync(support, $"/admin/orders/{orderId}/", $"/admin/orders/{orderId}/status/", ("status", "Confirmed"), ("note", "سنتصل بك اليوم"));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("سنتصل بك اليوم", await customer.GetStringAsync($"/orders/{number}/"));
        Assert.Contains($"تم تأكيد الطلب · {number}", await customer.GetStringAsync("/account/notifications/"));

        // Invalid jump is refused with a message; the staff note stays internal.
        await PostAsync(support, $"/admin/orders/{orderId}/", $"/admin/orders/{orderId}/status/", ("status", "Pending"));
        Assert.Contains("لا يمكن تغيير حالة الطلب", await support.GetStringAsync($"/admin/orders/{orderId}/"));
        await PostAsync(support, $"/admin/orders/{orderId}/", $"/admin/orders/{orderId}/note/", ("staffNote", "العميل يفضّل المساء"));
        Assert.Contains("العميل يفضّل المساء", await support.GetStringAsync($"/admin/orders/{orderId}/"));
        Assert.DoesNotContain("العميل يفضّل المساء", await customer.GetStringAsync($"/orders/{number}/"));

        var audit = await ScalarAsync(db => db.AuditLog.Select(a => a.Action + " " + a.UserEmail).ToListAsync());
        Assert.Contains("order.status desk@example.com", audit);
        Assert.Contains("order.note desk@example.com", audit);
    }

    // ------------------------------------------------------------------ catalog

    [Fact]
    public async Task New_products_with_images_go_live_and_fake_images_are_rejected()
    {
        var manager = await StaffAsync("cat@example.com", StaffRoles.Manager);
        var categoryId = await ScalarAsync(db => db.Categories.Select(c => c.Id).FirstAsync());

        // A text file named .png is refused, and nothing is written to disk.
        var fake = await PostMultipartAsync(manager, "/admin/products/new/", "/admin/products/new/",
            ProductFields("منتج تجريبي", "4.5", categoryId), ("images", "photo.png", Encoding.UTF8.GetBytes("not really an image")));
        Assert.Contains("الصيغ المسموحة", await fake.Content.ReadAsStringAsync());
        Assert.False(Directory.Exists(UploadsDir) && Directory.EnumerateFiles(UploadsDir).Any());

        var created = await PostMultipartAsync(manager, "/admin/products/new/", "/admin/products/new/",
            ProductFields("منتج تجريبي", "4.5", categoryId), ("images", "photo.png", TinyPng));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);

        var product = await ScalarAsync(db => db.Products.Include(p => p.Images).SingleAsync(p => p.Name == "منتج تجريبي"));
        Assert.Equal("منتج-تجريبي", product.Slug);
        var image = Assert.Single(product.Images);
        Assert.Matches("^/uploads/products/[0-9a-f]{32}\\.png$", image.Url);
        Assert.Equal(HttpStatusCode.OK, (await NewClient().GetAsync(image.Url)).StatusCode);

        var shop = await NewClient().GetStringAsync("/shop/");
        Assert.Contains("منتج تجريبي", shop);
        Assert.Contains("د.ا 4.50", await NewClient().GetStringAsync("/product/%D9%85%D9%86%D8%AA%D8%AC-%D8%AA%D8%AC%D8%B1%D9%8A%D8%A8%D9%8A/"));
    }

    [Fact]
    public async Task Product_edits_and_stock_changes_show_on_the_storefront_at_once()
    {
        var manager = await StaffAsync("editor@example.com", StaffRoles.Manager);
        var product = await ScalarAsync(db => db.Products.Include(p => p.Categories).SingleAsync(p => p.Id == Beirut));
        _ = await NewClient().GetStringAsync("/shop/"); // warm the catalog cache

        var fields = ProductFields(product.Name, "9.25", product.Categories.First().CategoryId, slug: product.Slug).ToList();
        var bad = await PostMultipartAsync(manager, $"/admin/products/{Beirut}/", $"/admin/products/{Beirut}/", [.. fields.Where(f => f.Item1 != "SalePrice"), ("SalePrice", "10")]);
        Assert.Contains("يجب أن يكون سعر التخفيض أقل من السعر الأساسي", await bad.Content.ReadAsStringAsync());

        var ok = await PostMultipartAsync(manager, $"/admin/products/{Beirut}/", $"/admin/products/{Beirut}/", [.. fields]);
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Contains("د.ا 9.25", await NewClient().GetStringAsync("/shop/"));

        var other = await ScalarAsync(db => db.Products.Where(p => p.Id != Beirut).Select(p => p.Slug).FirstAsync());
        var duplicate = await PostMultipartAsync(manager, $"/admin/products/{Beirut}/", $"/admin/products/{Beirut}/",
            [.. fields.Where(f => f.Item1 != "Slug"), ("Slug", other)]);
        Assert.Contains("يوجد منتج آخر بنفس الرابط", await duplicate.Content.ReadAsStringAsync());

        await PostAsync(manager, "/admin/products/", $"/admin/products/{Beirut}/stock/", ("stockQuantity", "0"), ("stockStatus", "OutOfStock"));
        var guest = NewClient();
        await guest.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        Assert.Contains("غير متوفر حاليًا", await guest.GetStringAsync("/cart/"));
    }

    [Fact]
    public async Task Categories_with_products_cannot_be_deleted()
    {
        var manager = await StaffAsync("cats@example.com", StaffRoles.Manager);
        Assert.Equal(HttpStatusCode.Redirect, (await PostAsync(manager, "/admin/categories/new/", "/admin/categories/new/", ("Name", "مناديل سفرة"), ("IsVisible", "true"), ("SortOrder", "9"))).StatusCode);
        var empty = await ScalarAsync(db => db.Categories.SingleAsync(c => c.Slug == "مناديل-سفرة"));
        var used = await ScalarAsync(db => db.ProductCategories.Select(pc => pc.CategoryId).FirstAsync());

        await PostAsync(manager, "/admin/categories/", $"/admin/categories/{used}/delete/");
        Assert.True(await ScalarAsync(db => db.Categories.AnyAsync(c => c.Id == used)));
        await PostAsync(manager, "/admin/categories/", $"/admin/categories/{empty.Id}/delete/");
        Assert.False(await ScalarAsync(db => db.Categories.AnyAsync(c => c.Id == empty.Id)));
    }

    [Fact]
    public async Task Coupons_created_in_the_admin_work_in_the_cart()
    {
        var manager = await StaffAsync("promo@example.com", StaffRoles.Manager);
        Assert.Contains("النسبة بين 1 و 100", await (await PostAsync(manager, "/admin/coupons/new/", "/admin/coupons/new/",
            ("Code", "TOO-MUCH"), ("Type", "Percent"), ("Amount", "150"), ("IsActive", "true"))).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await PostAsync(manager, "/admin/coupons/new/", "/admin/coupons/new/",
            ("Code", "welcome10"), ("Type", "Percent"), ("Amount", "10"), ("Description", "خصم الترحيب"), ("IsActive", "true"))).StatusCode);

        var shopper = NewClient();
        await shopper.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        await PostAsync(shopper, "/cart/", "/cart/coupon/", ("code", "WELCOME10"));
        Assert.Contains("خصم الترحيب", await shopper.GetStringAsync("/cart/"));
    }

    // ------------------------------------------------------------------ settings, staff, customers

    [Fact]
    public async Task Delivery_settings_saved_in_the_admin_apply_to_the_next_cart()
    {
        var admin = await StaffAsync("owner@example.com", StaffRoles.Admin);
        var all = StaffGovernorates();
        var saved = await PostAsync(admin, "/admin/settings/", "/admin/settings/",
            [("defaultFee", "3.5"), ("freeThreshold", ""), ("isEstimate", "false"), ("fee[عمّان]", "1.25"),
             ("allowGuests", "true"), ("cashOnDelivery", "true"), ("notifyEmail", ""), ("maxQuantity", "20"), .. all]);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        var shopper = NewClient();
        await shopper.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        var amman = await shopper.GetStringAsync("/cart/?governorate=%D8%B9%D9%85%D9%91%D8%A7%D9%86");
        Assert.Contains("د.ا 1.25", amman);
        Assert.DoesNotContain("(تقديري)", amman);
        Assert.Contains("د.ا 3.50", await shopper.GetStringAsync("/cart/?governorate=%D8%A5%D8%B1%D8%A8%D8%AF"));

        var invalid = await PostAsync(admin, "/admin/settings/", "/admin/settings/", ("defaultFee", "abc"), ("maxQuantity", "20"));
        var html = await invalid.Content.ReadAsStringAsync();
        Assert.Contains("أدخل رسوم التوصيل الافتراضية", html);
        Assert.Contains("اختر محافظة واحدة على الأقل", html);
        Assert.Contains("settings.update", string.Join(" ", await ScalarAsync(db => db.AuditLog.Select(a => a.Action).ToListAsync())));
    }

    [Fact]
    public async Task Staff_roles_are_granted_by_email_and_the_last_admin_is_protected()
    {
        var admin = await StaffAsync("boss@example.com", StaffRoles.Admin);
        await SignUpAsync("newhire@example.com");

        await PostAsync(admin, "/admin/staff/", "/admin/staff/grant/", ("email", "nobody@example.com"), ("role", StaffRoles.Manager));
        Assert.Contains("لا يوجد حساب بهذا البريد", await admin.GetStringAsync("/admin/staff/"));

        await PostAsync(admin, "/admin/staff/", "/admin/staff/grant/", ("email", "newhire@example.com"), ("role", StaffRoles.Manager));
        Assert.Contains("newhire@example.com", await admin.GetStringAsync("/admin/staff/"));

        // The only admin can't demote themself.
        await PostAsync(admin, "/admin/staff/", "/admin/staff/grant/", ("email", "boss@example.com"), ("role", StaffRoles.Support));
        Assert.Contains("لا يمكن إزالة آخر مدير للنظام", await admin.GetStringAsync("/admin/staff/"));
        var bossId = await UserIdAsync("boss@example.com");
        await PostAsync(admin, "/admin/staff/", $"/admin/staff/{bossId}/revoke/");
        Assert.Contains("لا يمكنك إزالة صلاحياتك بنفسك", await admin.GetStringAsync("/admin/staff/"));

        var hireId = await UserIdAsync("newhire@example.com");
        await PostAsync(admin, "/admin/staff/", $"/admin/staff/{hireId}/revoke/");
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        Assert.Empty(await users.GetRolesAsync((await users.FindByEmailAsync("newhire@example.com"))!));
    }

    [Fact]
    public async Task Locked_customers_cannot_sign_in()
    {
        var support = await StaffAsync("care@example.com", StaffRoles.Support);
        await SignUpAsync("blocked@example.com");
        var id = await UserIdAsync("blocked@example.com");
        await PostAsync(support, $"/admin/customers/{id}/", $"/admin/customers/{id}/lock/");

        var attempt = await LoginAsync(NewClient(), "blocked@example.com");
        Assert.Contains("تم إيقاف هذا الحساب", await attempt.Content.ReadAsStringAsync());

        await PostAsync(support, $"/admin/customers/{id}/", $"/admin/customers/{id}/lock/");
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(NewClient(), "blocked@example.com")).StatusCode);
    }

    [Fact]
    public async Task Exports_are_excel_friendly_and_neutralise_formulas()
    {
        var customer = await SignUpAsync("csv@example.com", withAddress: true, name: "=HYPERLINK(\"http://evil\")");
        await customer.GetAsync($"/cart/add/?add-to-cart={Beirut}");
        await PlaceAsync(customer, name: "=HYPERLINK(\"http://evil\")");

        var support = await StaffAsync("export@example.com", StaffRoles.Support);
        var response = await support.GetAsync("/admin/orders/export.csv");
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var csv = Encoding.UTF8.GetString(bytes);
        Assert.Contains("\"'=HYPERLINK(\"\"http://evil\"\")\"", csv);
        Assert.Contains("بيروت – 500 منديل", csv);

        Assert.Equal("\"'+1\"", AdminControllerBase.CsvCell("+1"));
        Assert.Equal("\"7.500\"", AdminControllerBase.CsvCell(7.5m));
    }

    [Fact]
    public async Task Make_admin_command_promotes_an_existing_account()
    {
        await SignUpAsync("founder@example.com");
        Assert.Equal(1, await StaffRoles.RunMakeAdminCommandAsync(_factory.Services, "missing@example.com"));
        Assert.Equal(0, await StaffRoles.RunMakeAdminCommandAsync(_factory.Services, "founder@example.com"));
        var founder = ClientFromLogin("founder@example.com");
        Assert.Equal(HttpStatusCode.OK, (await founder.GetAsync("/admin/settings/")).StatusCode);
    }

    // ------------------------------------------------------------------ helpers

    private string UploadsDir => Path.Combine(_factory.Services.GetRequiredService<ImageUploads>().Root, "products");

    /// <summary>A 1×1 PNG.</summary>
    private static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static (string, string)[] ProductFields(string name, string price, int categoryId, string slug = "") =>
    [
        ("Name", name), ("Slug", slug), ("RegularPrice", price), ("StockStatus", "InStock"), ("StockQuantity", "25"),
        ("IsPublished", "true"), ("IsPurchasable", "true"), ("IsFeatured", "false"), ("SortOrder", "0"),
        ("CategoryIds", categoryId.ToString()), ("ShortDescription", "وصف قصير"), ("SalePrice", "")
    ];

    private static (string, string)[] StaffGovernorates() =>
        [.. BeirutLights.Web.Services.Jordan.Governorates.Select(g => ("governorates", g))];

    private async Task<HttpClient> SignUpAsync(string email, bool withAddress = false, string name = "زبون")
    {
        var client = NewClient();
        var token = Token(await client.GetStringAsync("/account/register/"));
        var response = await client.PostAsync("/account/register/", Form(
            ("__RequestVerificationToken", token), ("FullName", name), ("Email", email), ("Phone", "0791234567"),
            ("Password", "Tissues2026"), ("ConfirmPassword", "Tissues2026")));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        if (withAddress)
            await PostAsync(client, "/account/addresses/new/", "/account/addresses/new/",
                ("Label", "المنزل"), ("RecipientName", name), ("Phone", "0791234567"), ("Governorate", "عمّان"),
                ("City", "خلدا"), ("Street", "شارع"), ("IsDefault", "true"));
        return client;
    }

    /// <summary>Signs up, gets a role, then signs in again (roles are read at sign-in).</summary>
    private async Task<HttpClient> StaffAsync(string email, string role)
    {
        await SignUpAsync(email);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            await users.AddToRoleAsync((await users.FindByEmailAsync(email))!, role);
        }
        return ClientFromLogin(email);
    }

    private HttpClient ClientFromLogin(string email)
    {
        var client = NewClient();
        Assert.Equal(HttpStatusCode.Redirect, LoginAsync(client, email).GetAwaiter().GetResult().StatusCode);
        return client;
    }

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email)
    {
        var token = Token(await client.GetStringAsync("/account/login/"));
        return await client.PostAsync("/account/login/", Form(("__RequestVerificationToken", token), ("Email", email), ("Password", "Tissues2026"), ("RememberMe", "false")));
    }

    private static async Task<string> PlaceAsync(HttpClient client, string name = "زبون")
    {
        var page = await client.GetStringAsync("/checkout/");
        var response = await client.PostAsync("/checkout/", Form(
            ("__RequestVerificationToken", Token(page)),
            ("ExpectedTotal", Regex.Match(page, "name=\"ExpectedTotal\" value=\"([^\"]*)\"").Groups[1].Value),
            ("FullName", name), ("Email", Regex.Match(page, "name=\"Email\" value=\"([^\"]*)\"").Groups[1].Value),
            ("Phone", "0791234567"), ("AddressId", Regex.Match(page, "name=\"AddressId\" value=\"(\\d+)\"").Groups[1].Value), ("PaymentMethod", "cod")));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return Regex.Match(response.Headers.Location!.OriginalString, "BL-\\d+").Value;
    }

    private async Task<T> ScalarAsync<T>(Func<StoreDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<StoreDbContext>());
    }

    private Task<string> UserIdAsync(string email) => ScalarAsync(db => db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string tokenPage, string url, params (string, string)[] fields)
    {
        var token = Token(await client.GetStringAsync(tokenPage));
        return await client.PostAsync(url, Form([("__RequestVerificationToken", token), .. fields]));
    }

    private static async Task<HttpResponseMessage> PostMultipartAsync(HttpClient client, string tokenPage, string url,
        (string, string)[] fields, params (string Name, string FileName, byte[] Bytes)[] files)
    {
        var content = new MultipartFormDataContent { { new StringContent(Token(await client.GetStringAsync(tokenPage))), "__RequestVerificationToken" } };
        foreach (var (k, v) in fields) content.Add(new StringContent(v), k);
        foreach (var f in files)
        {
            var part = new ByteArrayContent(f.Bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(part, f.Name, f.FileName);
        }
        return await client.PostAsync(url, content);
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
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
