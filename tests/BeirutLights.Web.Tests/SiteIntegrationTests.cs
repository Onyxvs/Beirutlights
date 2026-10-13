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
            builder.UseSetting("Analytics:FacebookPixelId", "");
            builder.UseEnvironment("Development");
        }
    }

    private readonly HttpClient _client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Homepage_renders_all_scenes_with_real_products()
    {
        var html = await _client.GetStringAsync("/");

        foreach (var marker in new[] { "data-scene=\"cinema\"", "data-scene=\"morph\"", "id=\"collection\"", "id=\"featured\"", "data-scene=\"spaces\"", "id=\"story\"", "data-scene=\"finale\"" })
            Assert.Contains(marker, html);

        Assert.Contains("العراقة – مناديل 180 منديل (10 عبوات)", html); // hero product from the catalog
        Assert.Contains("د.ا 2.75", html);                               // its real price
        Assert.Contains("https://beirutlights.com/cart/?add-to-cart=1798", html);
        Assert.Contains("<h1", html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<h1[ >]"));
        // Hero video: muted inline loop, file chosen client-side, linked to the فيروز product it shows
        Assert.Contains("data-promo-video", html);
        Assert.Contains("muted loop playsinline", html);
        Assert.Contains("/video/beirut-lights-promo-720.mp4", html);
        Assert.Contains("https://beirutlights.com/cart/?add-to-cart=1209", html);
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
    public async Task Product_page_has_buy_form_and_honest_structured_data()
    {
        var html = await _client.GetStringAsync("/product/%d8%a8%d9%8a%d8%b1%d9%88%d8%aa/");
        Assert.Contains("action=\"https://beirutlights.com/cart/\"", html);
        Assert.Contains("name=\"add-to-cart\" value=\"1210\"", html);
        Assert.Contains("\"@type\":\"Product\"", html);
        Assert.Contains("\"price\":\"7.00\"", html);
        Assert.Contains("\"priceCurrency\":\"JOD\"", html);
        Assert.DoesNotContain("aggregateRating", html);
    }
}
