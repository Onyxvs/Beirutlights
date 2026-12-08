using System.Diagnostics;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BeirutLights.Web.Controllers;

public class HomeController(ICatalogService catalog, HomeContentStore homeContent, PageContentStore pages) : Controller
{
    private const int FeaturedCount = 6;   // the live homepage shows six products
    private const string OffersSlug = "عروض";

    [HttpGet("/")]
    public async Task<IActionResult> Index([FromQuery(Name = "s")] string? search, CancellationToken ct)
    {
        // WordPress product search URLs (/?s=...&post_type=product) keep working.
        if (!string.IsNullOrWhiteSpace(search))
            return RedirectToActionPermanent(nameof(ShopController.Index), "Shop", new { s = search });

        var data = await catalog.GetCatalogAsync(ct);
        var byId = data.Products.ToDictionary(p => p.Id);

        ProductBeat? Beat(SceneBeat art) => byId.TryGetValue(art.ProductId, out var p) ? new ProductBeat(p, art) : null;

        var hero = Beat(SceneArt.Hero);
        var transformation = SceneArt.Transformation.Select(Beat).OfType<ProductBeat>().ToList();

        var categories = data.Categories
            .Where(c => c.Count > 0)
            .Select(c => new CategoryTile(
                c,
                SceneArt.ForCategory(c.Slug),
                data.Products.FirstOrDefault(p => p.Categories.Any(pc => pc.Id == c.Id))))
            .OrderBy(t => t.Art is null ? 1 : 0)
            .ThenByDescending(t => t.Category.Count)
            .ToList();

        // Bundles block: the real products of the store's offers category.
        static bool IsOffer(Product p) => p.Categories.Any(c => CatalogService.NormalizeSlug(c.Slug) == CatalogService.NormalizeSlug(OffersSlug));
        var content = homeContent.Load();
        // Products picked in the admin, in the chosen order; otherwise the automatic choice.
        List<Product> Picked(List<int> picks) => [.. picks.Select(id => byId.GetValueOrDefault(id)).OfType<Product>()];
        var offers = content.Bundles.ProductIds.Count > 0
            ? Picked(content.Bundles.ProductIds)
            : data.Products.Where(p => IsOffer(p) && p.MainImage is not null).Take(4).ToList();

        var featured = content.Products.ProductIds.Count > 0
            ? Picked(content.Products.ProductIds)
            : data.Products
                .Where(p => p.InStock && p.MainImage is not null && !IsOffer(p))
                .Take(FeaturedCount)
                .ToList();

        byId.TryGetValue(SceneArt.EnvironmentProductId, out var envProduct);
        var promoProduct = content.Hero.FeaturedProductId is { } promoId ? byId.GetValueOrDefault(promoId) : null;

        ViewData["Seo"] = new SeoMeta(
            "أضواء بيروت | مناديل ورقية فاخرة – Beirut Lights Luxurious Paper Tissues",
            "أضواء بيروت لصناعة المناديل الورقية الفاخرة في الأردن: مناديل وجه، رول مطبخ وتواليت رول بنعومة فائقة وامتصاص فعّال. تسوّق ماستر، فيروز، مونتروزا، مسايا، العراقة وفريز.",
            "/");

        return View(new HomeViewModel(hero, transformation, categories, featured, envProduct, SceneArt.Environments, data.Products.Count, promoProduct, offers, content));
    }

    [HttpGet("/about-us")]
    public IActionResult About()
    {
        ViewData["Seo"] = new SeoMeta(
            "من نحن – أضواء بيروت لصناعة المناديل الورقية الفاخرة",
            "شركة أضواء بيروت لصناعة منتجات الورق الصحي: مناديل ورقية عالية الجودة بنعومة فائقة وامتصاص فعّال، مع سرعة في تجهيز وتسليم الطلبات.",
            "/about-us/");
        return View(pages.Load<AboutPageContent>(AboutPageContent.Key));
    }

    [HttpGet("/contact")]
    public IActionResult Contact()
    {
        ViewData["Seo"] = new SeoMeta(
            "تواصل معنا – أضواء بيروت لصناعة المناديل الورقية الفاخرة",
            "تواصل مع أضواء بيروت للمبيعات والدعم: الهاتف، البريد الإلكتروني، والعنوان في مدينة سحاب الصناعية – عمّان، الأردن.",
            "/contact/");
        return View(pages.Load<ContactPageContent>(ContactPageContent.Key));
    }

    [Route("/error/{code:int?}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int? code)
    {
        var status = code ?? 500;
        Response.StatusCode = status;
        ViewData["Seo"] = new SeoMeta(
            status == 404 ? "الصفحة غير موجودة – أضواء بيروت" : "حدث خطأ – أضواء بيروت",
            "أضواء بيروت لصناعة المناديل الورقية الفاخرة",
            NoIndex: true);
        return View(new ErrorViewModel
        {
            StatusCode = status,
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
    }
}
