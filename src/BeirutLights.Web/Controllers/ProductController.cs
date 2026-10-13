using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BeirutLights.Web.Controllers;

public class ProductController(ICatalogService catalog) : Controller
{
    [HttpGet("/product/{slug}")]
    public async Task<IActionResult> Details(string slug, CancellationToken ct)
    {
        var product = await catalog.GetProductBySlugAsync(slug, ct);
        if (product is null) return NotFound();

        var data = await catalog.GetCatalogAsync(ct);
        var categoryIds = product.Categories.Select(c => c.Id).ToHashSet();
        var related = data.Products
            .Where(p => p.Id != product.Id && p.Categories.Any(c => categoryIds.Contains(c.Id)))
            .Take(4)
            .ToList();

        ViewData["Seo"] = new SeoMeta(
            $"{product.Name} – أضواء بيروت",
            Truncate(product.SummaryText, 158),
            $"/product/{Uri.EscapeDataString(product.Slug)}/",
            product.MainImage?.Src,
            "product");

        return View(new ProductDetailsViewModel(product, related));
    }

    private static string Truncate(string text, int max)
    {
        if (text.Length <= max) return text;
        var cut = text.LastIndexOf(' ', max - 1);
        return text[..(cut > 0 ? cut : max - 1)] + "…";
    }
}
