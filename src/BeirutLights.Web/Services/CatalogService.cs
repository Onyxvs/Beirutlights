using BeirutLights.Web.Models;
using BeirutLights.Web.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

public interface ICatalogService
{
    Task<CatalogData> GetCatalogAsync(CancellationToken ct = default);
    Task<Product?> GetProductBySlugAsync(string slug, CancellationToken ct = default);
    Task<Category?> GetCategoryBySlugAsync(string slug, CancellationToken ct = default);
}

/// <summary>
/// Reads the live catalog from the WooCommerce Store API (public, read-only, no credentials),
/// caches it in memory, and falls back to the bundled App_Data snapshot if the store is unreachable.
/// </summary>
public sealed class CatalogService(
    HttpClient http,
    IMemoryCache cache,
    IOptions<StoreOptions> options,
    IWebHostEnvironment env,
    ILogger<CatalogService> logger) : ICatalogService
{
    private const string CacheKey = "catalog:v1";
    private const int PageSize = 100;
    private const int MaxPages = 10;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly StoreOptions _options = options.Value;

    public async Task<CatalogData> GetCatalogAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey, out CatalogData? cached) && cached is not null) return cached;

        await Gate.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(CacheKey, out cached) && cached is not null) return cached;

            CatalogData data;
            TimeSpan ttl;
            if (_options.UseSnapshotOnly)
            {
                data = await LoadSnapshotAsync(ct);
                ttl = TimeSpan.FromHours(12);
            }
            else
            {
                try
                {
                    data = await LoadLiveAsync(ct);
                    ttl = TimeSpan.FromMinutes(Math.Max(1, _options.CacheMinutes));
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
                {
                    logger.LogWarning(ex, "Store API unavailable at {BaseUrl}; serving bundled catalog snapshot", _options.TrimmedBaseUrl);
                    data = await LoadSnapshotAsync(ct);
                    ttl = TimeSpan.FromMinutes(Math.Max(1, _options.FallbackRetryMinutes));
                }
            }

            cache.Set(CacheKey, data, ttl);
            return data;
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<Product?> GetProductBySlugAsync(string slug, CancellationToken ct = default)
    {
        var key = NormalizeSlug(slug);
        var catalog = await GetCatalogAsync(ct);
        return catalog.Products.FirstOrDefault(p => NormalizeSlug(p.Slug) == key);
    }

    public async Task<Category?> GetCategoryBySlugAsync(string slug, CancellationToken ct = default)
    {
        var key = NormalizeSlug(slug);
        var catalog = await GetCatalogAsync(ct);
        return catalog.Categories.FirstOrDefault(c => NormalizeSlug(c.Slug) == key);
    }

    /// <summary>Accepts either decoded ("فريز-500") or percent-encoded ("%d9%81...") slugs.</summary>
    public static string NormalizeSlug(string? slug) =>
        string.IsNullOrWhiteSpace(slug) ? "" : Uri.UnescapeDataString(slug.Trim().Trim('/')).ToLowerInvariant();

    private async Task<CatalogData> LoadLiveAsync(CancellationToken ct)
    {
        var products = new List<Product>();
        for (var page = 1; page <= MaxPages; page++)
        {
            using var response = await http.GetAsync($"wp-json/wc/store/v1/products?per_page={PageSize}&page={page}", ct);
            response.EnsureSuccessStatusCode();
            var batch = StoreApiMapper.MapProducts(await response.Content.ReadAsStringAsync(ct));
            products.AddRange(batch);

            var totalPages = response.Headers.TryGetValues("X-WP-TotalPages", out var values)
                && int.TryParse(values.FirstOrDefault(), out var t) ? t : 1;
            if (page >= totalPages || batch.Count < PageSize) break;
        }

        var categoriesJson = await http.GetStringAsync($"wp-json/wc/store/v1/products/categories?per_page={PageSize}", ct);
        var categories = StoreApiMapper.MapCategories(categoriesJson);

        if (products.Count == 0) throw new InvalidOperationException("Store API returned no products.");
        return new CatalogData(products, categories, CatalogSource.Live, DateTimeOffset.UtcNow);
    }

    private async Task<CatalogData> LoadSnapshotAsync(CancellationToken ct)
    {
        var productsJson = await File.ReadAllTextAsync(Path.Combine(env.ContentRootPath, _options.SnapshotProductsPath), ct);
        var categoriesJson = await File.ReadAllTextAsync(Path.Combine(env.ContentRootPath, _options.SnapshotCategoriesPath), ct);
        return new CatalogData(
            StoreApiMapper.MapProducts(productsJson),
            StoreApiMapper.MapCategories(categoriesJson),
            CatalogSource.Snapshot,
            DateTimeOffset.UtcNow);
    }
}
