using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<StoreOptions>(builder.Configuration.GetSection(StoreOptions.SectionName));
builder.Services.Configure<BrandOptions>(builder.Configuration.GetSection(BrandOptions.SectionName));
builder.Services.Configure<AnalyticsOptions>(builder.Configuration.GetSection(AnalyticsOptions.SectionName));

builder.Services.AddMemoryCache();
builder.Services.AddResponseCompression(o => o.EnableForHttps = true); // HTML pages (static assets are pre-compressed)
builder.Services.AddSingleton<StoreLinks>();
builder.Services.AddHttpClient<ICatalogService, CatalogService>((sp, http) =>
{
    var store = sp.GetRequiredService<IOptions<StoreOptions>>().Value;
    http.BaseAddress = new Uri(store.TrimmedBaseUrl + "/");
    http.Timeout = TimeSpan.FromSeconds(Math.Max(2, store.RequestTimeoutSeconds));
    http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BeirutLightsWeb", "1.0"));
    http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
});

builder.Services.AddControllersWithViews();
// Emit Arabic text as-is instead of &#x...; entities (Razor only allows Basic Latin by default).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
builder.Services.AddRouting(o =>
{
    o.LowercaseUrls = false; // Arabic slugs are matched case-insensitively by the catalog service.
    o.AppendTrailingSlash = true; // Match WordPress permalinks (/shop/, /product/x/).
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error/500");
    app.UseHsts();
}

app.UseResponseCompression();
app.UseStatusCodePagesWithReExecute("/error/{0}");
app.UseHttpsRedirection();

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["X-Frame-Options"] = "SAMEORIGIN";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

app.UseRouting();
app.UseAuthorization();

app.MapStaticAssets();
app.MapControllers().WithStaticAssets();

app.Run();

public partial class Program;
