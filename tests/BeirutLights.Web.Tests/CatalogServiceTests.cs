using System.Net;
using BeirutLights.Web.Models;
using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace BeirutLights.Web.Tests;

public class CatalogServiceTests
{
    [Fact]
    public async Task Falls_back_to_bundled_snapshot_when_store_is_unreachable()
    {
        var catalog = await Create(new ThrowingHandler()).GetCatalogAsync();

        Assert.Equal(CatalogSource.Snapshot, catalog.Source);
        Assert.Equal(14, catalog.Products.Count);
    }

    [Fact]
    public async Task Uses_live_store_api_when_available()
    {
        var products = TestPaths.Snapshot("catalog-products.json");
        var categories = TestPaths.Snapshot("catalog-categories.json");
        var handler = new StubHandler(req => req.RequestUri!.AbsolutePath.EndsWith("/categories") ? categories : products);

        var catalog = await Create(handler).GetCatalogAsync();

        Assert.Equal(CatalogSource.Live, catalog.Source);
        Assert.Contains(handler.Requests, u => u.Contains("wp-json/wc/store/v1/products?per_page=100&page=1"));
    }

    [Theory]
    [InlineData("بيروت")]
    [InlineData("%d8%a8%d9%8a%d8%b1%d9%88%d8%aa")]
    [InlineData("%D8%A8%D9%8A%D8%B1%D9%88%D8%AA/")]
    public async Task Finds_products_by_decoded_or_encoded_slug(string slug)
    {
        var product = await Create(new ThrowingHandler()).GetProductBySlugAsync(slug);
        Assert.Equal(1210, product?.Id);
    }

    [Fact]
    public async Task Unknown_slug_returns_null() =>
        Assert.Null(await Create(new ThrowingHandler()).GetProductBySlugAsync("does-not-exist"));

    private static CatalogService Create(HttpMessageHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://store.test/") },
            new MemoryCache(new MemoryCacheOptions()),
            Microsoft.Extensions.Options.Options.Create(new StoreOptions { BaseUrl = "https://store.test" }),
            new TestEnv(),
            NullLogger<CatalogService>.Instance);

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("offline");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, string> body) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!.PathAndQuery.TrimStart('/'));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body(request)) });
        }
    }

    private sealed class TestEnv : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "BeirutLights.Web";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = TestPaths.WebProject;
        public string EnvironmentName { get; set; } = "Test";
        public string WebRootPath { get; set; } = Path.Combine(TestPaths.WebProject, "wwwroot");
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
