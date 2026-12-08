using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Data;

public static class StoreDatabase
{
    public const string DefaultConnectionString = "Data Source=App_Data/store.db";

    /// <summary>
    /// SQLite resolves relative paths against the process working directory; anchor them to the content root
    /// instead, so the app finds the same database however it is started.
    /// </summary>
    public static string ResolveConnectionString(string? configured, string contentRoot)
    {
        var builder = new SqliteConnectionStringBuilder(string.IsNullOrWhiteSpace(configured) ? DefaultConnectionString : configured);
        if (!string.IsNullOrEmpty(builder.DataSource)
            && builder.DataSource != ":memory:"
            && !builder.DataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            && !Path.IsPathRooted(builder.DataSource))
        {
            builder.DataSource = Path.GetFullPath(Path.Combine(contentRoot, builder.DataSource));
        }
        if (!string.IsNullOrEmpty(builder.DataSource) && Path.IsPathRooted(builder.DataSource))
            Directory.CreateDirectory(Path.GetDirectoryName(builder.DataSource)!);
        return builder.ToString();
    }

    /// <summary>Applies pending migrations and, if configured, seeds an empty catalog from WooCommerce.</summary>
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<StoreDbContext>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(StoreDatabase));

        await db.Database.MigrateAsync(ct);
        // WAL lets the storefront keep reading while the admin or an import writes.
        if (db.Database.IsSqlite()) await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);

        var store = sp.GetRequiredService<IOptions<StoreOptions>>().Value;
        if (store.SeedEmptyDatabase && !await db.Products.AnyAsync(ct))
        {
            logger.LogInformation("Store database has no products; importing the catalog from WooCommerce");
            await sp.GetRequiredService<CatalogImporter>().ImportAsync(ct);
            DbCatalogService.Invalidate(sp.GetRequiredService<IMemoryCache>());
        }
    }

    /// <summary>`dotnet BeirutLights.Web.dll import-catalog`: re-sync the catalog from WooCommerce, then exit.</summary>
    public static async Task<int> RunImportCommandAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        await db.Database.MigrateAsync();
        var result = await scope.ServiceProvider.GetRequiredService<CatalogImporter>().ImportAsync();
        Console.WriteLine($"Imported from {result.Source}: categories +{result.CategoriesAdded} ~{result.CategoriesUpdated}, products +{result.ProductsAdded} ~{result.ProductsUpdated}");
        return 0;
    }
}
