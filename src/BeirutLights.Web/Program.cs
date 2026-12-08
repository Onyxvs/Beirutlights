using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using BeirutLights.Web.Data;
using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StoreOptions = BeirutLights.Web.Options.StoreOptions; // Identity has its own StoreOptions

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<StoreOptions>(builder.Configuration.GetSection(StoreOptions.SectionName));
builder.Services.Configure<BrandOptions>(builder.Configuration.GetSection(BrandOptions.SectionName));
builder.Services.Configure<AnalyticsOptions>(builder.Configuration.GetSection(AnalyticsOptions.SectionName));
builder.Services.Configure<CommerceOptions>(builder.Configuration.GetSection(CommerceOptions.SectionName));
// Settings edited in the admin are layered over appsettings.json (read per request via IOptionsSnapshot).
builder.Services.AddSingleton<CommerceSettingsStore>();
builder.Services.AddSingleton<HomeContentStore>();
builder.Services.AddSingleton<PageContentStore>();
builder.Services.AddSingleton<IPostConfigureOptions<BrandOptions>, BrandSettingsPostConfigure>();
builder.Services.AddSingleton<IPostConfigureOptions<CommerceOptions>, CommerceSettingsPostConfigure>();

// The store's own database: a SQLite file under App_Data by default, or PostgreSQL when Database:Provider is
// "Postgres" (connection string in ConnectionStrings:Postgres). See README → Database.
var connectionString = StoreDatabase.ResolveConnectionString(
    builder.Configuration.GetConnectionString("Store"), builder.Environment.ContentRootPath);
if (DatabaseProvider.IsPostgres(builder.Configuration))
{
    DatabaseProvider.UseCompatibleTimestamps();
    var postgres = DatabaseProvider.PostgresConnectionString(builder.Configuration);
    builder.Services.AddDbContext<StoreDbContext, PostgresStoreDbContext>(o => o.UseNpgsql(postgres));
}
else
{
    builder.Services.AddDbContext<StoreDbContext>(o => o.UseSqlite(connectionString));
}

// Customer accounts (ASP.NET Core Identity)
builder.Services
    .AddIdentity<AppUser, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.SignIn.RequireConfirmedAccount = false; // turned on once an email account is configured
    })
    .AddEntityFrameworkStores<StoreDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<ArabicIdentityErrorDescriber>();
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(3));
// Re-check each sign-in against the account every minute, so removed staff roles and locked accounts take effect quickly.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "bl.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.LoginPath = "/account/login/";
    o.LogoutPath = "/account/logout/";
    o.AccessDeniedPath = "/account/access-denied/";
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
});
// Keys that sign the auth cookie and reset links survive restarts and redeploys.
builder.Services.AddDataProtection()
    .SetApplicationName("BeirutLights")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")));

// Email: SMTP when Email:Host is set; otherwise logged in Development and unavailable in Production.
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
if (builder.Configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>()?.IsConfigured == true)
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
else if (builder.Environment.IsDevelopment())
    builder.Services.AddSingleton<IEmailSender, LogEmailSender>();
else
    builder.Services.AddSingleton<IEmailSender, DisabledEmailSender>();

// Sign-in, sign-up and password reset: per-IP limit against password guessing and form spam.
var authPermitPerMinute = builder.Configuration.GetValue("RateLimits:AuthPerMinute", 10);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPermitPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddMemoryCache();
builder.Services.AddResponseCompression(o => o.EnableForHttps = true); // HTML pages (static assets are pre-compressed)
builder.Services.AddSingleton<StoreLinks>();
// WooCommerce Store API reader: the import source (and the catalog itself when Store:Source = WooCommerce).
builder.Services.AddHttpClient<CatalogService>((sp, http) =>
{
    var store = sp.GetRequiredService<IOptions<StoreOptions>>().Value;
    http.BaseAddress = new Uri(store.TrimmedBaseUrl + "/");
    http.Timeout = TimeSpan.FromSeconds(Math.Max(2, store.RequestTimeoutSeconds));
    http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BeirutLightsWeb", "1.0"));
    http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
});
builder.Services.AddScoped<CatalogImporter>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<WishlistService>();
builder.Services.AddScoped<AuditLog>();
builder.Services.AddSingleton<ImageUploads>();
builder.Services.AddAuthorization(StaffRoles.AddPolicies);
builder.Services.AddHostedService<CartCleanupService>();
if (builder.Configuration.GetValue(StoreOptions.SectionName + ":" + nameof(StoreOptions.Source), CatalogSourceMode.Database) == CatalogSourceMode.Database)
    builder.Services.AddScoped<ICatalogService, DbCatalogService>();
else
    builder.Services.AddScoped<ICatalogService>(sp => sp.GetRequiredService<CatalogService>());

// Every form post (sign-in, profile, addresses, …) must carry the anti-forgery token.
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
// Emit Arabic text as-is instead of &#x...; entities (Razor only allows Basic Latin by default).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
builder.Services.AddRouting(o =>
{
    o.LowercaseUrls = false; // Arabic slugs are matched case-insensitively by the catalog service.
    o.AppendTrailingSlash = true; // Match WordPress permalinks (/shop/, /product/x/).
});

var app = builder.Build();

if (args.Contains("copy-to-postgres"))
    return await PostgresCopy.RunAsync(app.Configuration, connectionString, replace: args.Contains("--replace"));
if (args.Contains("import-catalog"))
    return await StoreDatabase.RunImportCommandAsync(app.Services);
if (Array.IndexOf(args, "make-admin") is >= 0 and var i && i + 1 < args.Length)
    return await StaffRoles.RunMakeAdminCommandAsync(app.Services, args[i + 1]);
if (Array.IndexOf(args, "create-admin") is >= 0 and var k && k + 2 < args.Length)
    return await StaffRoles.RunCreateAdminCommandAsync(app.Services, args[k + 1], args[k + 2]);

await StoreDatabase.InitializeAsync(app.Services);
await using (var scope = app.Services.CreateAsyncScope())
    await StaffRoles.EnsureRolesAsync(scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>());

// HTTPS is forced (redirect + HSTS) only on the site's own domain (Brand:SiteUrl, with or without www). Temporary
// hosting addresses such as *.ctempurl.com often have no certificate, and redirecting them would make the site unreachable.
var siteHost = new Uri(app.Configuration["Brand:SiteUrl"] is { Length: > 0 } siteUrl ? siteUrl : "https://beirutlights.com").Host;
bool IsOwnDomain(HttpContext ctx) =>
    ctx.Request.Host.Host.Equals(siteHost, StringComparison.OrdinalIgnoreCase)
    || ctx.Request.Host.Host.Equals("www." + siteHost, StringComparison.OrdinalIgnoreCase);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error/500");
    app.UseWhen(IsOwnDomain, b => b.UseHsts());
}

app.UseResponseCompression();
// Numbers in forms (prices, fees, quantities) are always "7.50": parse them the same way on every server,
// whatever its regional settings. Views format Arabic text, numbers and dates explicitly.
var invariant = System.Globalization.CultureInfo.InvariantCulture;
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(invariant),
    SupportedCultures = [invariant],
    SupportedUICultures = [invariant]
});
app.UseStatusCodePagesWithReExecute("/error/{0}");
app.UseWhen(ctx => app.Environment.IsDevelopment() || IsOwnDomain(ctx), b => b.UseHttpsRedirection());

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["X-Frame-Options"] = "SAMEORIGIN";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

// Old WordPress / WooCommerce links (my-account, wishlist, wp-admin, ?add-to-cart=…) keep working after the switch.
app.Use(async (context, next) =>
{
    if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
    {
        var nativeCart = context.RequestServices.GetRequiredService<IOptionsSnapshot<CommerceOptions>>().Value.NativeCart;
        if (LegacyRedirects.Resolve(context.Request.Path.Value ?? "/", context.Request.Query, nativeCart) is { } redirect)
        {
            context.Response.Redirect(redirect.Location, redirect.Permanent);
            return;
        }
    }
    await next();
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
// Product images uploaded in the admin (App_Data/uploads, kept across redeploys).
var uploads = app.Services.GetRequiredService<ImageUploads>();
Directory.CreateDirectory(uploads.Root);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(uploads.Root),
    RequestPath = ImageUploads.UrlPrefix,
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public, max-age=2592000"
});
app.MapControllers().WithStaticAssets();

await app.RunAsync();
return 0;

public partial class Program;
