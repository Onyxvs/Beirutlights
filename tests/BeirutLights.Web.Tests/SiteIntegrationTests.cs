using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BeirutLights.Web.Tests;

/// <summary>End-to-end HTTP tests against the real MVC pipeline, using the bundled catalog snapshot.</summary>
public class SiteIntegrationTests(SiteIntegrationTests.Factory factory) : IClassFixture<SiteIntegrationTests.Factory>
{
    public sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Store:UseSnapshotOnly", "true");
            builder.UseSetting("Database:Provider", "Sqlite"); // never the developer's PostgreSQL
            builder.UseSetting("Analytics:FacebookPixelId", "");
            builder.UseEnvironment("Development");
        }
    }

    private readonly HttpClient _client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Homepage_renders_all_scenes_with_real_products()
    {
        var html = await _client.GetStringAsync("/");

        foreach (var marker in new[] { "id=\"top\"", "id=\"categories\"", "id=\"bundles\"", "id=\"products\"", "id=\"private-label\"", "id=\"about\"", "id=\"contact\"" })
            Assert.Contains(marker, html);

        Assert.Contains("ماستر – 340 منديل (10 عبوات) مع حبة زيادة", html); // hero product from the catalog
        Assert.Contains("د.ا 7.00", html);                                 // its real price
        Assert.Contains("/cart/add/?add-to-cart=1857", html);
        Assert.Contains("<h1", html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<h1[ >]"));
        // Hero video: muted inline loop, file chosen client-side, linked to the فريز product it shows
        Assert.Contains("data-promo-video", html);
        Assert.Contains("muted loop playsinline", html);
        Assert.Contains("/video/beirut-lights-lifestyle-720.mp4", html);
        Assert.Contains("/cart/add/?add-to-cart=510", html);
        Assert.Contains("rel=\"canonical\" href=\"https://beirutlights.com/\"", html);
        Assert.Contains("og:image", html);
    }

    [Theory]
    [InlineData("/shop/")]
    [InlineData("/shop")]
    [InlineData("/product-category/%D8%B9%D8%B1%D9%88%D8%B6/")]
    [InlineData("/product-category/%d9%85%d9%86%d8%a7%d8%af%d9%8a%d9%84-%d9%88%d8%ac%d9%87/")]
    [InlineData("/product/%d8%a8%d9%8a%d8%b1%d9%88%d8%aa/")]
    [InlineData("/about-us/")]
    [InlineData("/contact/")]
    public async Task Public_pages_return_ok(string url)
    {
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/product/not-a-product/")]
    [InlineData("/product-category/nope/")]
    [InlineData("/no-such-page")]
    public async Task Unknown_urls_return_branded_404(string url)
    {
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("لم نعثر على هذه الصفحة", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Wordpress_search_urls_redirect_to_shop_search()
    {
        var response = await _client.GetAsync("/?s=master&post_type=product");
        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal("/shop/?s=master", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Shop_search_filters_products()
    {
        var html = await _client.GetStringAsync("/shop/?s=" + Uri.EscapeDataString("فريز"));
        Assert.Contains("فريز – 500 منديل", html);
        Assert.DoesNotContain("مسايا – 600 منديل", html);
        Assert.Contains("noindex", html);
    }

    [Fact]
    public async Task Robots_and_sitemap_list_the_public_pages()
    {
        var robots = await _client.GetStringAsync("/robots.txt");
        Assert.Contains("Disallow: /admin/", robots);
        Assert.Contains("Sitemap: https://beirutlights.com/sitemap.xml", robots);

        var sitemap = await _client.GetStringAsync("/sitemap.xml");
        Assert.Contains("<loc>https://beirutlights.com/shop/</loc>", sitemap);
        Assert.Contains("<loc>https://beirutlights.com/product/%D8%A8%D9%8A%D8%B1%D9%88%D8%AA/</loc>", sitemap);
        Assert.DoesNotContain("/admin/", sitemap);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/sitemap_index.xml")).StatusCode);
    }

    [Fact]
    public async Task Product_photos_are_served_by_this_site_at_their_wordpress_paths()
    {
        // The catalog keeps the WordPress image URLs; the files themselves now live in wwwroot/wp-content/uploads.
        var response = await _client.GetAsync("/wp-content/uploads/2024/11/3-300x300.png");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Product_page_has_buy_form_and_honest_structured_data()
    {
        var html = await _client.GetStringAsync("/product/%d8%a8%d9%8a%d8%b1%d9%88%d8%aa/");
        Assert.Contains("action=\"/cart/add/\"", html);
        Assert.Contains("name=\"add-to-cart\" value=\"1210\"", html);
        Assert.Contains("\"@type\":\"Product\"", html);
        Assert.Contains("\"price\":\"7.00\"", html);
        Assert.Contains("\"priceCurrency\":\"JOD\"", html);
        Assert.DoesNotContain("aggregateRating", html);
    }
}
