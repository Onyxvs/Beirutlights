using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

/// <summary>
/// Serves the catalog from the store database, mapped to the same records the views already use.
/// Only published products are listed; the whole catalog is small, so it is cached as one snapshot
/// and the cache is dropped whenever the catalog changes (<see cref="Invalidate"/>).
/// </summary>
public sealed class DbCatalogService(
    StoreDbContext db,
    IMemoryCache cache,
    IOptions<CommerceOptions> commerce,
    IOptionsSnapshot<BrandOptions> brand) : ICatalogService
{
    private const string CacheKey = "catalog:db:v1";
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    public static void Invalidate(IMemoryCache cache) => cache.Remove(CacheKey);

    public async Task<CatalogData> GetCatalogAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey, out CatalogData? cached) && cached is not null) return cached;

        var categories = await db.Categories.AsNoTracking()
            .Where(c => c.IsVisible)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
            .ToListAsync(ct);
        var products = await db.Products.AsNoTracking()
            .Where(p => p.IsPublished)
            .Include(p => p.Images)
            .Include(p => p.Categories).ThenInclude(pc => pc.Category)
            .OrderBy(p => p.SortOrder).ThenByDescending(p => p.Id)
            .AsSplitQuery()
            .ToListAsync(ct);

        var siteUrl = brand.Value.SiteUrl.TrimEnd('/');
        var mappedProducts = products.Select(p => MapProduct(p, siteUrl)).ToList();
        var counts = mappedProducts.SelectMany(p => p.Categories).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.Count());
        var mappedCategories = categories.Select(c => new Category
        {
            Id = c.Id,
            Name = c.Name,
            Slug = c.Slug,
            Permalink = siteUrl + SiteUrls.Category(c.Slug),
            Description = c.Description,
            Count = counts.GetValueOrDefault(c.Id)
        }).ToList();

        var data = new CatalogData(mappedProducts, mappedCategories, CatalogSource.Database, DateTimeOffset.UtcNow);
        cache.Set(CacheKey, data, Ttl);
        return data;
    }

    public async Task<Product?> GetProductBySlugAsync(string slug, CancellationToken ct = default)
    {
        var key = CatalogService.NormalizeSlug(slug);
        var catalog = await GetCatalogAsync(ct);
        return catalog.Products.FirstOrDefault(p => CatalogService.NormalizeSlug(p.Slug) == key);
    }

    public async Task<Category?> GetCategoryBySlugAsync(string slug, CancellationToken ct = default)
    {
        var key = CatalogService.NormalizeSlug(slug);
        var catalog = await GetCatalogAsync(ct);
        return catalog.Categories.FirstOrDefault(c => CatalogService.NormalizeSlug(c.Slug) == key);
    }

    private Product MapProduct(ProductEntity p, string siteUrl)
    {
        var options = commerce.Value;
        Money Money(decimal amount) => new(amount, options.PricePrefix, options.PriceSuffix, options.Currency);

        return new Product
        {
            Id = p.Id,
            Name = p.Name,
            Slug = p.Slug,
            Permalink = siteUrl + SiteUrls.Product(p.Slug),
            Sku = p.Sku,
            Price = Money(p.EffectivePrice),
            RegularPrice = Money(p.RegularPrice),
            OnSale = p.OnSale,
            InStock = p.StockStatus != StockStatus.OutOfStock && p.StockQuantity is not <= 0,
            IsPurchasable = p.IsPurchasable,
            LowStockRemaining = p.StockQuantity is > 0 and <= 5 ? p.StockQuantity : null,
            Summary = SplitParagraphs(p.ShortDescription),
            Description = SplitParagraphs(p.Description),
            Images = p.Images.OrderBy(i => i.SortOrder)
                .Select(i => new ProductImage(i.Url, i.Srcset, null, i.ThumbnailUrl, i.ThumbnailSrcset, string.IsNullOrEmpty(i.Alt) ? p.Name : i.Alt))
                .ToList(),
            Categories = p.Categories.OrderBy(pc => pc.Position)
                .Where(pc => pc.Category.IsVisible)
                .Select(pc => new CategoryRef(pc.CategoryId, pc.Category.Name, pc.Category.Slug))
                .ToList()
        };
    }

    private static IReadOnlyList<string> SplitParagraphs(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
