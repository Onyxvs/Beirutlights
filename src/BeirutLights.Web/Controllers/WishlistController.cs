using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BeirutLights.Web.Controllers;

/// <summary>"المفضلة": the customer's wishlist. Guests are sent to sign in first (heart buttons link there).</summary>
[Authorize]
[Route("account/wishlist")]
public class WishlistController(WishlistService wishlist, ICatalogService catalog, UserManager<AppUser> users) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var ids = await wishlist.ProductIdsAsync(users.GetUserId(User)!, ct);
        var products = (await catalog.GetCatalogAsync(ct)).Products.ToDictionary(p => p.Id);
        ViewData["Seo"] = new SeoMeta("المفضلة – أضواء بيروت", "منتجاتك المفضلة في متجر أضواء بيروت.", NoIndex: true);
        return View(ids.Where(products.ContainsKey).Select(id => products[id]).ToList());
    }

    /// <summary>Adds or removes a product, then returns to the page the heart was clicked on.</summary>
    [HttpPost("toggle")]
    public async Task<IActionResult> Toggle(int productId, string? returnUrl, CancellationToken ct)
    {
        var added = await wishlist.ToggleAsync(users.GetUserId(User)!, productId, ct);
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) && !returnUrl.StartsWith("/account/wishlist", StringComparison.OrdinalIgnoreCase))
            return LocalRedirect(returnUrl); // the filled/empty heart on that page is the feedback

        // Messages are shown on account pages only, so set one just when landing on the wishlist.
        TempData["Flash"] = added ? "أُضيف المنتج إلى المفضلة." : "أُزيل المنتج من المفضلة.";
        return RedirectToAction(nameof(Index));
    }
}
