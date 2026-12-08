using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BeirutLights.Web.Controllers;

public class ShopController(ICatalogService catalog, PageContentStore pages) : Controller
{
    /// <summary>Sort keys mirror WooCommerce's <c>orderby</c> values so existing URLs keep their meaning.</summary>
    public static readonly IReadOnlyList<(string Key, string Label)> SortOptions =
    [
        ("menu_order", "الترتيب الافتراضي"),
        ("price", "السعر: من الأقل إلى الأعلى"),
        ("price-desc", "السعر: من الأعلى إلى الأقل"),
        ("date", "الأحدث")
    ];

    [HttpGet("/shop")]
    public Task<IActionResult> Index([FromQuery(Name = "s")] string? q, [FromQuery] string? orderby, CancellationToken ct) =>
        Render(null, q, orderby, ct);

    [HttpGet("/product-category/{slug}")]
    public async Task<IActionResult> Category(string slug, [FromQuery(Name = "s")] string? q, [FromQuery] string? orderby, CancellationToken ct)
    {
        var category = await catalog.GetCategoryBySlugAsync(slug, ct);
        if (category is null) return NotFound();
        return await Render(category, q, orderby, ct);
    }

    private async Task<IActionResult> Render(Category? category, string? q, string? orderby, CancellationToken ct)
    {
        var data = await catalog.GetCatalogAsync(ct);
        IEnumerable<Product> scope = data.Products;
        if (category is not null) scope = scope.Where(p => p.Categories.Any(c => c.Id == category.Id));
        var scoped = scope.ToList();

        var query = q?.Trim();
        IEnumerable<Product> results = scoped;
        if (!string.IsNullOrEmpty(query))
        {
            var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            results = results.Where(p => terms.All(t =>
                p.Name.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                p.SummaryText.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                p.Categories.Any(c => c.Name.Contains(t, StringComparison.OrdinalIgnoreCase)) ||
                (p.Sku?.Contains(t, StringComparison.OrdinalIgnoreCase) ?? false)));
        }

        var sort = SortOptions.Any(o => o.Key == orderby) ? orderby! : "menu_order";
        results = sort switch
        {
            "price" => results.OrderBy(p => p.Price.Amount),
            "price-desc" => results.OrderByDescending(p => p.Price.Amount),
            "date" => results.OrderByDescending(p => p.Id),
            _ => results
        };

        var page = pages.Load<ShopPageContent>(ShopPageContent.Key);
        var title = category is null ? page.Title : category.Name;
        ViewData["Seo"] = new SeoMeta(
            string.IsNullOrEmpty(query)
                ? $"{title} – أضواء بيروت لصناعة المناديل الورقية الفاخرة"
                : $"نتائج البحث عن “{query}” – أضواء بيروت",
            category?.Description ?? (category is null
                ? (string.IsNullOrWhiteSpace(page.MetaDescription) ? page.Lead ?? page.Title : page.MetaDescription)
                : $"تسوّق {category.Name} من أضواء بيروت لصناعة المناديل الورقية الفاخرة."),
            category is null ? "/shop/" : $"/product-category/{Uri.EscapeDataString(category.Slug)}/",
            NoIndex: !string.IsNullOrEmpty(query));

        ViewData["ShopPage"] = page;
        return View("Index", new ShopViewModel(results.ToList(), data.Categories.Where(c => c.Count > 0).ToList(), category, query, sort, scoped.Count));
    }
}
