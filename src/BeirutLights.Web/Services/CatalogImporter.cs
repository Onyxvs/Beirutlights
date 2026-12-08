using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Services;

public sealed record CatalogImportResult(int CategoriesAdded, int CategoriesUpdated, int ProductsAdded, int ProductsUpdated, CatalogSource Source);

/// <summary>
/// Copies the WooCommerce catalog (live Store API, or the bundled snapshot when offline) into the store database.
/// IDs and slugs are kept, so product URLs and existing links stay valid. Records that exist only in the database
/// (created in the admin) are never touched or deleted.
/// </summary>
public sealed class CatalogImporter(StoreDbContext db, CatalogService woo, ILogger<CatalogImporter> logger)
{
    public async Task<CatalogImportResult> ImportAsync(CancellationToken ct = default)
    {
        var source = await woo.GetCatalogAsync(ct);
        var now = DateTime.UtcNow;

        // --- Categories ---
        var existingCategories = await db.Categories.ToDictionaryAsync(c => c.Id, ct);
        int catAdded = 0, catUpdated = 0;
        for (var i = 0; i < source.Categories.Count; i++)
        {
            var c = source.Categories[i];
            if (!existingCategories.TryGetValue(c.Id, out var entity))
            {
                entity = new CategoryEntity { Id = c.Id, Name = c.Name, Slug = c.Slug, CreatedAt = now };
                db.Categories.Add(entity);
                existingCategories[c.Id] = entity;
                catAdded++;
            }
            else catUpdated++;

            entity.Name = c.Name;
            entity.Slug = c.Slug;
            entity.Description = c.Description;
            entity.SortOrder = i;
            entity.UpdatedAt = now;
        }

        // --- Products ---
        var ids = source.Products.Select(p => p.Id).ToList();
        var existingProducts = await db.Products
            .Include(p => p.Images)
            .Include(p => p.Categories)
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        int prodAdded = 0, prodUpdated = 0;
        for (var i = 0; i < source.Products.Count; i++)
        {
            var p = source.Products[i];
            if (!existingProducts.TryGetValue(p.Id, out var entity))
            {
                entity = new ProductEntity { Id = p.Id, Name = p.Name, Slug = p.Slug, CreatedAt = now };
                db.Products.Add(entity);
                prodAdded++;
            }
            else prodUpdated++;

            entity.Name = p.Name;
            entity.Slug = p.Slug;
            entity.Sku = string.IsNullOrWhiteSpace(p.Sku) ? null : p.Sku;
            entity.RegularPrice = p.RegularPrice.Amount;
            entity.SalePrice = p.OnSale && p.Price.Amount < p.RegularPrice.Amount ? p.Price.Amount : null;
            entity.ShortDescription = JoinParagraphs(p.Summary);
            entity.Description = JoinParagraphs(p.Description);
            entity.StockStatus = p.InStock ? StockStatus.InStock : StockStatus.OutOfStock;
            entity.IsPurchasable = p.IsPurchasable;
            entity.IsPublished = true;
            entity.SortOrder = i;
            entity.UpdatedAt = now;

            entity.Images.Clear();
            for (var j = 0; j < p.Images.Count; j++)
            {
                var img = p.Images[j];
                entity.Images.Add(new ProductImageEntity
                {
                    Url = img.Src, Srcset = img.Srcset,
                    ThumbnailUrl = img.Thumbnail, ThumbnailSrcset = img.ThumbnailSrcset,
                    Alt = img.Alt, SortOrder = j
                });
            }

            entity.Categories.Clear();
            for (var j = 0; j < p.Categories.Count; j++)
            {
                var categoryId = p.Categories[j].Id;
                if (existingCategories.ContainsKey(categoryId))
                    entity.Categories.Add(new ProductCategory { ProductId = p.Id, CategoryId = categoryId, Position = j });
            }
        }

        await db.SaveChangesAsync(ct);
        var result = new CatalogImportResult(catAdded, catUpdated, prodAdded, prodUpdated, source.Source);
        logger.LogInformation("Catalog import from {Source}: categories +{CatAdded} ~{CatUpdated}, products +{ProdAdded} ~{ProdUpdated}",
            source.Source, catAdded, catUpdated, prodAdded, prodUpdated);
        return result;
    }

    private static string? JoinParagraphs(IReadOnlyList<string> paragraphs) =>
        paragraphs.Count == 0 ? null : string.Join("\n\n", paragraphs);
}
