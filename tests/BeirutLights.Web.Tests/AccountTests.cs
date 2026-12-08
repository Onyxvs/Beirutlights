using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BeirutLights.Web.Tests;

/// <summary>Customer accounts end to end: real MVC pipeline, Identity and a throwaway SQLite database.</summary>
public sealed partial class AccountTests : IDisposable
{
    private const string Password = "Tissues2026";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"beirutlights-acc-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public AccountTests() : this(authPerMinute: 1000) { }

    private AccountTests(int authPerMinute)
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Store", $"Data Source={_dbPath}");
            b.UseSetting("Database:Provider", "Sqlite"); // never the developer's PostgreSQL
            b.UseSetting("Store:UseSnapshotOnly", "true");
            b.UseSetting("Analytics:FacebookPixelId", "");
            b.UseSetting("RateLimits:AuthPerMinute", authPerMinute.ToString());
            b.UseEnvironment("Development");
        });
    }

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    // ------------------------------------------------------------------ sign-up / sign-in

    [Fact]
    public async Task Account_pages_require_sign_in()
    {
        var response = await NewClient().GetAsync("/account/");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("http://localhost/account/login/", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Register_signs_the_customer_in_and_normalises_the_phone()
    {
        var client = NewClient();
        var response = await RegisterAsync(client, "salma@example.com", phone: "079 123 4567");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account", response.Headers.Location!.OriginalString.TrimEnd('/'));

        var html = await client.GetStringAsync("/account/");
        Assert.Contains("أهلًا سلمى", html);

        await using var scope = _factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync("salma@example.com");
        Assert.Equal("+962791234567", user!.PhoneNumber);
        Assert.NotEqual(Password, user.PasswordHash); // stored hashed
    }

    [Fact]
    public async Task Register_rejects_invalid_phone_short_password_and_duplicate_email()
    {
        var client = NewClient();
        var bad = await RegisterAsync(client, "a@example.com", phone: "12345");
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
        Assert.Contains("أدخل رقم هاتف أردني صحيح", await bad.Content.ReadAsStringAsync());

        var weak = await RegisterAsync(NewClient(), "b@example.com", password: "short");
        Assert.Contains("يجب ألا تقل كلمة المرور عن 8 أحرف", await weak.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Redirect, (await RegisterAsync(NewClient(), "c@example.com")).StatusCode);
        var duplicate = await RegisterAsync(NewClient(), "C@example.com");
        Assert.Contains("هذا البريد الإلكتروني مسجّل لدينا بالفعل", await duplicate.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_rejects_wrong_password_with_a_generic_message_and_locks_out_after_five_failures()
    {
        await RegisterAsync(NewClient(), "lock@example.com");
        var client = NewClient();

        var unknown = await LoginAsync(client, "nobody@example.com", Password);
        Assert.Contains("البريد الإلكتروني أو كلمة المرور غير صحيحة", await unknown.Content.ReadAsStringAsync());

        for (var i = 0; i < 5; i++) await LoginAsync(client, "lock@example.com", "wrong-password-1");
        var locked = await LoginAsync(client, "lock@example.com", Password);
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        Assert.Contains("تم إيقاف تسجيل الدخول مؤقتًا", await locked.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_returns_to_local_pages_only()
    {
        await RegisterAsync(NewClient(), "return@example.com");

        var local = await LoginAsync(NewClient(), "return@example.com", Password, returnUrl: "/shop/");
        Assert.Equal("/shop/", local.Headers.Location!.OriginalString);

        var external = await LoginAsync(NewClient(), "return@example.com", Password, returnUrl: "https://evil.example/");
        Assert.Equal("/account", external.Headers.Location!.OriginalString.TrimEnd('/'));
    }

    [Fact]
    public async Task Posts_without_the_antiforgery_token_are_rejected()
    {
        var response = await NewClient().PostAsync("/account/login/", Form(("Email", "x@example.com"), ("Password", Password)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var client = NewClient();
        await RegisterAsync(client, "bye@example.com");
        var token = Token(await client.GetStringAsync("/account/"));
        await client.PostAsync("/account/logout/", Form(("__RequestVerificationToken", token)));
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/account/")).StatusCode);
    }

    // ------------------------------------------------------------------ profile & password

    [Fact]
    public async Task Changing_the_email_requires_the_current_password()
    {
        var client = NewClient();
        await RegisterAsync(client, "old@example.com");

        var without = await PostFormAsync(client, "/account/profile/",
            ("FullName", "سلمى أحمد"), ("Phone", "0781234567"), ("Email", "new@example.com"), ("CurrentPassword", ""));
        Assert.Contains("أدخل كلمة المرور الحالية لتغيير البريد الإلكتروني", await without.Content.ReadAsStringAsync());

        var with = await PostFormAsync(client, "/account/profile/",
            ("FullName", "سلمى أحمد"), ("Phone", "0781234567"), ("Email", "new@example.com"), ("CurrentPassword", Password));
        Assert.Equal(HttpStatusCode.Redirect, with.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(NewClient(), "new@example.com", Password)).StatusCode);
    }

    [Fact]
    public async Task Password_change_and_reset_take_effect()
    {
        var client = NewClient();
        await RegisterAsync(client, "pw@example.com");

        var wrong = await PostFormAsync(client, "/account/password/",
            ("CurrentPassword", "not-it-123"), ("NewPassword", "Changed2026"), ("ConfirmPassword", "Changed2026"));
        Assert.Contains("كلمة المرور الحالية غير صحيحة", await wrong.Content.ReadAsStringAsync());

        var ok = await PostFormAsync(client, "/account/password/",
            ("CurrentPassword", Password), ("NewPassword", "Changed2026"), ("ConfirmPassword", "Changed2026"));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(NewClient(), "pw@example.com", "Changed2026")).StatusCode);

        // Reset through the emailed link (Development logs the email; the token is generated the same way here).
        var forgot = await PostFormAsync(NewClient(), "/account/forgot-password/", ("Email", "pw@example.com"));
        Assert.Equal("/account/forgot-password/sent", forgot.Headers.Location!.OriginalString.TrimEnd('/'));

        string code;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var token = await users.GeneratePasswordResetTokenAsync((await users.FindByEmailAsync("pw@example.com"))!);
            code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        }
        var resetClient = NewClient();
        var form = await resetClient.GetStringAsync($"/account/reset-password/?email=pw%40example.com&code={code}");
        var reset = await resetClient.PostAsync("/account/reset-password/", Form(
            ("__RequestVerificationToken", Token(form)), ("Email", "pw@example.com"), ("Code", code),
            ("Password", "Reset2026x"), ("ConfirmPassword", "Reset2026x")));
        Assert.Equal(HttpStatusCode.Redirect, reset.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(NewClient(), "pw@example.com", "Reset2026x")).StatusCode);

        var tampered = await resetClient.PostAsync("/account/reset-password/", Form(
            ("__RequestVerificationToken", Token(form)), ("Email", "pw@example.com"), ("Code", "bogus"),
            ("Password", "Another2026"), ("ConfirmPassword", "Another2026")));
        Assert.Contains("انتهت صلاحية الرابط أو أنه غير صالح", await tampered.Content.ReadAsStringAsync());
    }

    // ------------------------------------------------------------------ addresses

    [Fact]
    public async Task Addresses_keep_exactly_one_default_and_belong_to_their_owner()
    {
        var owner = NewClient();
        await RegisterAsync(owner, "owner@example.com");

        Assert.Equal(HttpStatusCode.Redirect, (await AddAddressAsync(owner, "المنزل", isDefault: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await AddAddressAsync(owner, "العمل", isDefault: true)).StatusCode);

        int homeId, workId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var list = await db.Addresses.OrderBy(a => a.Id).ToListAsync();
            Assert.Equal(2, list.Count);
            Assert.Equal(["المنزل", "العمل"], list.Select(a => a.Label));
            Assert.False(list[0].IsDefault);
            Assert.True(list[1].IsDefault);  // the newer address took over as default
            Assert.Equal("+962791234567", list[0].Phone);
            (homeId, workId) = (list[0].Id, list[1].Id);
        }

        // Another customer can neither read, edit nor delete them.
        var other = NewClient();
        await RegisterAsync(other, "other@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/account/addresses/{homeId}/edit/")).StatusCode);
        var token = Token(await other.GetStringAsync("/account/addresses/"));
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/account/addresses/{homeId}/delete/", Form(("__RequestVerificationToken", token)))).StatusCode);

        // Deleting the default promotes the remaining address.
        var ownerToken = Token(await owner.GetStringAsync("/account/addresses/"));
        Assert.Equal(HttpStatusCode.Redirect, (await owner.PostAsync($"/account/addresses/{workId}/delete/", Form(("__RequestVerificationToken", ownerToken)))).StatusCode);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var remaining = await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Addresses.SingleAsync();
            Assert.Equal(homeId, remaining.Id);
            Assert.True(remaining.IsDefault);
        }
    }

    [Fact]
    public async Task Address_validation_rejects_unknown_governorate_and_bad_phone()
    {
        var client = NewClient();
        await RegisterAsync(client, "val@example.com");
        var response = await PostFormAsync(client, "/account/addresses/new/",
            ("Label", "المنزل"), ("RecipientName", "سلمى"), ("Phone", "123"), ("Governorate", "دمشق"),
            ("City", "خلدا"), ("Street", "شارع وصفي التل"), ("IsDefault", "false"));
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("اختر المحافظة من القائمة", html);
        Assert.Contains("أدخل رقم هاتف أردني صحيح", html);
    }

    // ------------------------------------------------------------------ rate limit & phone rules

    [Fact]
    public async Task Sign_in_is_rate_limited_per_client()
    {
        using var limited = new AccountTests(authPerMinute: 2);
        var client = limited.NewClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            var token = Token(await client.GetStringAsync("/account/login/"));
            statuses.Add((await client.PostAsync("/account/login/", Form(
                ("__RequestVerificationToken", token), ("Email", "x@example.com"), ("Password", "whatever1")))).StatusCode);
        }
        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }

    [Theory]
    [InlineData("0791234567", "+962791234567")]
    [InlineData("079 123 4567", "+962791234567")]
    [InlineData("+962 78 123 4567", "+962781234567")]
    [InlineData("00962771234567", "+962771234567")]
    [InlineData("٠٧٩١٢٣٤٥٦٧", "+962791234567")]
    [InlineData("0761234567", null)] // not a mobile operator prefix
    [InlineData("065123456", null)]   // landline
    [InlineData("12345", null)]
    public void Jordanian_mobile_numbers_are_normalised(string input, string? expected) =>
        Assert.Equal(expected, Jordan.NormalizeMobile(input));

    // ------------------------------------------------------------------ helpers

    private async Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string phone = "0791234567", string password = Password)
    {
        var token = Token(await client.GetStringAsync("/account/register/"));
        return await client.PostAsync("/account/register/", Form(
            ("__RequestVerificationToken", token), ("FullName", "سلمى أحمد"), ("Email", email), ("Phone", phone),
            ("Password", password), ("ConfirmPassword", password)));
    }

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password, string? returnUrl = null)
    {
        var token = Token(await client.GetStringAsync("/account/login/"));
        return await client.PostAsync("/account/login/", Form(
            ("__RequestVerificationToken", token), ("Email", email), ("Password", password),
            ("RememberMe", "false"), ("ReturnUrl", returnUrl ?? "")));
    }

    private static Task<HttpResponseMessage> AddAddressAsync(HttpClient client, string label, bool isDefault) =>
        PostFormAsync(client, "/account/addresses/new/",
            ("Label", label), ("RecipientName", "سلمى أحمد"), ("Phone", "0791234567"), ("Governorate", "عمّان"),
            ("City", "خلدا"), ("Street", "شارع وصفي التل"), ("Building", "12"), ("IsDefault", isDefault ? "true" : "false"));

    /// <summary>GETs the page first (for the antiforgery token), then posts the form.</summary>
    private static async Task<HttpResponseMessage> PostFormAsync(HttpClient client, string url, params (string, string)[] fields)
    {
        var token = Token(await client.GetStringAsync(url));
        return await client.PostAsync(url, Form([("__RequestVerificationToken", token), .. fields]));
    }

    private static FormUrlEncodedContent Form(params (string Key, string Value)[] fields) =>
        new(fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)));

    private static string Token(string html) => TokenPattern().Match(html) is { Success: true } m
        ? WebUtility.HtmlDecode(m.Groups[1].Value)
        : throw new InvalidOperationException("No antiforgery token on the page.");

    [GeneratedRegex("""name="__RequestVerificationToken"[^>]*value="([^"]+)"|value="([^"]+)"[^>]*name="__RequestVerificationToken" """)]
    private static partial Regex TokenPattern();

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
            try { File.Delete(_dbPath + suffix); } catch (IOException) { }
    }
}
