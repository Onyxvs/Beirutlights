using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace BeirutLights.Web.Tests;

/// <summary>The store database: WooCommerce import and the database-backed catalog.</summary>
public sealed class StoreDatabaseTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"beirutlights-test-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public StoreDatabaseTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Store", $"Data Source={_dbPath}");
            b.UseSetting("Database:Provider", "Sqlite"); // never the developer's PostgreSQL
            b.UseSetting("Store:UseSnapshotOnly", "true"); // import from the bundled WooCommerce snapshot
            b.UseSetting("Analytics:FacebookPixelId", "");
            b.UseEnvironment("Development");
        });
        _ = _factory.Server; // start the host: migrations + seeding run here
    }

    [Fact]
    public async Task Seeded_database_reproduces_the_woocommerce_catalog()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var woo = await scope.ServiceProvider.GetRequiredService<CatalogService>().GetCatalogAsync();
        var db = await scope.ServiceProvider.GetRequiredService<ICatalogService>().GetCatalogAsync();

        Assert.Equal(CatalogSource.Database, db.Source);
        Assert.Equal(woo.Products.Count, db.Products.Count);
        foreach (var expected in woo.Products)
        {
            var actual = Assert.Single(db.Products, p => p.Id == expected.Id);
            Assert.Equal(expected.Name, actual.Name);
            Assert.Equal(expected.Slug, actual.Slug);
            Assert.Equal(expected.Price.Display, actual.Price.Display);
            Assert.Equal(expected.RegularPrice.Display, actual.RegularPrice.Display);
            Assert.Equal(expected.OnSale && expected.Price.Amount < expected.RegularPrice.Amount, actual.OnSale);
            Assert.Equal(expected.InStock, actual.InStock);
            Assert.Equal(expected.Categories.Select(c => c.Id), actual.Categories.Select(c => c.Id));
            Assert.Equal(expected.Images.Select(i => i.Src), actual.Images.Select(i => i.Src));
            Assert.Equal(expected.Description, actual.Description);
        }
        Assert.Equal(woo.Categories.Select(c => c.Slug).Order(), db.Categories.Select(c => c.Slug).Order());
    }

    [Fact]
    public async Task Reimport_updates_in_place_and_keeps_products_created_in_the_store()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var ctx = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        var before = await ctx.Products.CountAsync();

        ctx.Products.Add(new ProductEntity { Id = 900_001, Name = "منتج من لوحة التحكم", Slug = "admin-only-product", RegularPrice = 3.5m });
        await ctx.SaveChangesAsync();

        var result = await scope.ServiceProvider.GetRequiredService<CatalogImporter>().ImportAsync();

        Assert.Equal(0, result.ProductsAdded);
        Assert.Equal(before, result.ProductsUpdated);
        Assert.Equal(before + 1, await ctx.Products.CountAsync());
        Assert.True(await ctx.Products.AnyAsync(p => p.Slug == "admin-only-product"));
    }

    [Fact]
    public async Task Unpublished_products_are_not_listed_or_reachable()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
            var product = await ctx.Products.OrderBy(p => p.Id).FirstAsync();
            product.IsPublished = false;
            await ctx.SaveChangesAsync();
            DbCatalogService.Invalidate(scope.ServiceProvider.GetRequiredService<IMemoryCache>());

            var catalog = scope.ServiceProvider.GetRequiredService<ICatalogService>();
            Assert.DoesNotContain((await catalog.GetCatalogAsync()).Products, p => p.Id == product.Id);
            Assert.Null(await catalog.GetProductBySlugAsync(product.Slug));

            var response = await _factory.CreateClient().GetAsync(SiteUrls.Product(product.Slug));
            Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
            try { File.Delete(_dbPath + suffix); } catch (IOException) { }
    }
}
