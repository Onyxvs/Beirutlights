using System.Text.RegularExpressions;
using BeirutLights.Web.Areas.Admin.Models;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BeirutLights.Web.Areas.Admin.Controllers;

[Route("admin/products")]
[Authorize(Policy = StaffRoles.CanManageCatalog)]
public sealed partial class ProductsController(StoreDbContext db, IMemoryCache cache, AuditLog audit, ImageUploads uploads) : AdminControllerBase
{
    public const int MaxImages = 10;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string? filter, int? category, CancellationToken ct)
    {
        Title("المنتجات");
        var query = db.Products.AsNoTracking().Include(p => p.Images).Include(p => p.Categories).ThenInclude(c => c.Category).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(p => p.Name.Contains(q.Trim()) || (p.Sku != null && p.Sku.Contains(q.Trim())));
        if (category is { } c) query = query.Where(p => p.Categories.Any(pc => pc.CategoryId == c));
        query = filter switch
        {
            "hidden" => query.Where(p => !p.IsPublished),
            "low" => query.Where(p => p.StockStatus == StockStatus.OutOfStock || (p.StockQuantity != null && p.StockQuantity <= DashboardController.LowStockThreshold)),
            "featured" => query.Where(p => p.IsFeatured),
            _ => query
        };
        var products = await query.OrderBy(p => p.SortOrder).ThenByDescending(p => p.Id).AsSplitQuery().ToListAsync(ct);
        var categories = await db.Categories.AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync(ct);
        return View(new ProductListModel(products, categories, q, filter, category));
    }

    [HttpGet("new")]
    public async Task<IActionResult> New(CancellationToken ct)
    {
        Title("منتج جديد");
        return View("Form", new ProductFormModel(new ProductInput(), null, await CategoriesAsync(ct), []));
    }

    [HttpPost("new")]
    public async Task<IActionResult> Create(ProductInput input, List<IFormFile>? images, CancellationToken ct)
    {
        var product = new ProductEntity { Name = "", Slug = "" };
        // Validate everything before writing any file, so a rejected form leaves no orphan uploads.
        if (!await ValidateAsync(input, null, ct) || !await AttachUploadsAsync(product, images, ct))
            return View("Form", new ProductFormModel(input, null, await CategoriesAsync(ct), []));

        Apply(product, input);
        await SetCategoriesAsync(product, input.CategoryIds, ct);
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        audit.Add("product.create", "Product", product.Id, product.Name);
        await db.SaveChangesAsync(ct);
        DbCatalogService.Invalidate(cache);
        Flash("تمت إضافة المنتج.");
        return RedirectToAction(nameof(Edit), new { id = product.Id });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var p = await LoadAsync(id, ct);
        if (p is null) return NotFound();
        Title(p.Name);
        var input = new ProductInput
        {
            Name = p.Name, Slug = p.Slug, Sku = p.Sku, RegularPrice = p.RegularPrice, SalePrice = p.SalePrice,
            ShortDescription = p.ShortDescription, Description = p.Description, StockStatus = p.StockStatus,
            StockQuantity = p.StockQuantity, IsPublished = p.IsPublished, IsPurchasable = p.IsPurchasable,
            IsFeatured = p.IsFeatured, SortOrder = p.SortOrder, CategoryIds = p.Categories.Select(c => c.CategoryId).ToList()
        };
        return View("Form", new ProductFormModel(input, id, await CategoriesAsync(ct), p.Images.OrderBy(i => i.SortOrder).ToList()));
    }

    [HttpPost("{id:int}")]
    public async Task<IActionResult> Update(int id, ProductInput input, List<IFormFile>? images, CancellationToken ct)
    {
        var p = await LoadAsync(id, ct);
        if (p is null) return NotFound();
        Title(p.Name);

        foreach (var image in p.Images.Where(i => input.RemoveImageIds.Contains(i.Id)).ToList()) p.Images.Remove(image);
        if (!await ValidateAsync(input, id, ct) || !await AttachUploadsAsync(p, images, ct))
            return View("Form", new ProductFormModel(input, id, await CategoriesAsync(ct), p.Images.OrderBy(i => i.SortOrder).ToList()));

        if (input.MainImageId is { } main && p.Images.FirstOrDefault(i => i.Id == main) is { } first)
        {
            var ordered = p.Images.OrderBy(i => i.Id == first.Id ? 0 : 1).ThenBy(i => i.SortOrder).ToList();
            for (var i = 0; i < ordered.Count; i++) ordered[i].SortOrder = i;
        }
        var before = $"{p.RegularPrice:0.000}/{p.SalePrice:0.000}/{p.StockQuantity}/{p.IsPublished}";
        Apply(p, input);
        await SetCategoriesAsync(p, input.CategoryIds, ct);
        audit.Add("product.update", "Product", p.Id, $"{p.Name}: price/sale/stock/published {before} → {p.RegularPrice:0.000}/{p.SalePrice:0.000}/{p.StockQuantity}/{p.IsPublished}");
        await db.SaveChangesAsync(ct);
        DbCatalogService.Invalidate(cache);
        Flash("تم حفظ المنتج.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Quick stock edit from the product list.</summary>
    [HttpPost("{id:int}/stock")]
    public async Task<IActionResult> UpdateStock(int id, string? stockQuantity, StockStatus stockStatus, string? returnUrl, CancellationToken ct)
    {
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return NotFound();
        int? quantity = int.TryParse(stockQuantity, out var q) && q >= 0 ? q : null;
        audit.Add("product.stock", "Product", p.Id, $"{p.Name}: {p.StockQuantity?.ToString() ?? "—"} → {quantity?.ToString() ?? "—"}, {p.StockStatus} → {stockStatus}");
        p.StockQuantity = quantity;
        p.StockStatus = stockStatus;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        DbCatalogService.Invalidate(cache);
        Flash($"تم تحديث مخزون «{p.Name}».");
        return returnUrl is not null && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }

    [HttpGet("export.csv")]
    public async Task<IActionResult> Export(CancellationToken ct)
    {
        var products = await db.Products.AsNoTracking().Include(p => p.Categories).ThenInclude(c => c.Category).OrderBy(p => p.SortOrder).ToListAsync(ct);
        await audit.WriteAsync("product.export", "Product", null, $"{products.Count} rows", ct);
        return Csv($"products-{StoreTime.Now:yyyyMMdd-HHmm}.csv",
            ["المعرف", "الاسم", "الرمز", "السعر", "سعر التخفيض", "المخزون", "الحالة", "ظاهر", "المبيعات", "الفئات"],
            products.Select(p => new object?[]
            {
                p.Id, p.Name, p.Sku, p.RegularPrice, p.SalePrice, p.StockQuantity, p.StockStatus, p.IsPublished ? "نعم" : "لا",
                p.TotalSales, string.Join(" | ", p.Categories.Select(c => c.Category.Name))
            }));
    }

    // ------------------------------------------------------------------ helpers

    private Task<ProductEntity?> LoadAsync(int id, CancellationToken ct) =>
        db.Products.Include(p => p.Images).Include(p => p.Categories).FirstOrDefaultAsync(p => p.Id == id, ct);

    private Task<List<CategoryEntity>> CategoriesAsync(CancellationToken ct) =>
        db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);

    private async Task<bool> ValidateAsync(ProductInput input, int? id, CancellationToken ct)
    {
        input.Slug = Slugify(string.IsNullOrWhiteSpace(input.Slug) ? input.Name : input.Slug);
        if (input.Slug.Length == 0) ModelState.AddModelError(nameof(input.Slug), "أدخل رابطًا صالحًا للمنتج.");
        else if (await db.Products.AnyAsync(p => p.Slug == input.Slug && p.Id != id, ct))
            ModelState.AddModelError(nameof(input.Slug), "يوجد منتج آخر بنفس الرابط.");
        if (input.SalePrice is { } sale && sale >= input.RegularPrice)
            ModelState.AddModelError(nameof(input.SalePrice), "يجب أن يكون سعر التخفيض أقل من السعر الأساسي.");
        if (input.RegularPrice <= 0) ModelState.AddModelError(nameof(input.RegularPrice), "أدخل سعر المنتج.");
        return ModelState.IsValid;
    }

    private async Task<bool> AttachUploadsAsync(ProductEntity product, List<IFormFile>? files, CancellationToken ct)
    {
        if (files is null || files.Count == 0) return true;
        if (product.Images.Count + files.Count > MaxImages)
        {
            ModelState.AddModelError("images", $"الحد الأقصى {MaxImages} صور للمنتج.");
            return false;
        }
        // Check every file first; save only when all are acceptable.
        foreach (var file in files)
            if (await uploads.CheckAsync(file, ct) is { } error)
                ModelState.AddModelError("images", $"{file.FileName}: {error}");
        if (!ModelState.IsValid) return false;

        var next = product.Images.Count == 0 ? 0 : product.Images.Max(i => i.SortOrder) + 1;
        foreach (var file in files)
        {
            var url = await uploads.SaveProductImageAsync(file, ct);
            product.Images.Add(new ProductImageEntity { Url = url, ThumbnailUrl = url, Alt = "", SortOrder = next++ });
        }
        return true;
    }

    private static void Apply(ProductEntity p, ProductInput i)
    {
        p.Name = i.Name.Trim();
        p.Slug = i.Slug!;
        p.Sku = string.IsNullOrWhiteSpace(i.Sku) ? null : i.Sku.Trim();
        p.RegularPrice = i.RegularPrice;
        p.SalePrice = i.SalePrice;
        p.ShortDescription = Normalize(i.ShortDescription);
        p.Description = Normalize(i.Description);
        p.StockStatus = i.StockStatus;
        p.StockQuantity = i.StockQuantity;
        p.IsPublished = i.IsPublished;
        p.IsPurchasable = i.IsPurchasable;
        p.IsFeatured = i.IsFeatured;
        p.SortOrder = i.SortOrder;
        p.UpdatedAt = DateTime.UtcNow;
    }

    private async Task SetCategoriesAsync(ProductEntity p, List<int> ids, CancellationToken ct)
    {
        var valid = await db.Categories.Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct);
        p.Categories.RemoveAll(pc => !valid.Contains(pc.CategoryId));
        for (var i = 0; i < ids.Count; i++)
        {
            if (!valid.Contains(ids[i])) continue;
            var link = p.Categories.FirstOrDefault(pc => pc.CategoryId == ids[i]);
            if (link is null) p.Categories.Add(link = new ProductCategory { CategoryId = ids[i] });
            link.Position = i;
        }
    }

    /// <summary>Paragraphs separated by blank lines (the storefront's description format); trims stray whitespace.</summary>
    private static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var paragraphs = Regex.Split(text.Replace("\r\n", "\n").Trim(), @"\n\s*\n").Select(p => p.Trim()).Where(p => p.Length > 0);
        return string.Join("\n\n", paragraphs);
    }

    /// <summary>URL slug like WordPress's: Arabic and Latin letters/digits, words joined by "-".</summary>
    public static string Slugify(string text)
    {
        var slug = SlugJunk().Replace(text.Trim().ToLowerInvariant(), "-").Trim('-');
        return slug.Length > 200 ? slug[..200].Trim('-') : slug;
    }

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+")]
    private static partial Regex SlugJunk();
}
