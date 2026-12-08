using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BeirutLights.Web.Data;

namespace BeirutLights.Web.Controllers;

/// <summary>The store's own shopping cart.</summary>
[Route("cart")]
public class CartController(CartService cart, StoreDbContext db, UserManager<AppUser> users) : Controller
{
    /// <summary>The native checkout exists (platform phase 4); the cart links to it.</summary>
    public const bool CheckoutAvailable = true;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? governorate, CancellationToken ct)
    {
        NoIndex();
        // Delivery estimate: the governorate picked on the page, else the customer's default address.
        if (governorate is null && users.GetUserId(User) is { } userId)
        {
            governorate = await db.Addresses.AsNoTracking()
                .Where(a => a.UserId == userId)
                .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id)
                .Select(a => a.Governorate)
                .FirstOrDefaultAsync(ct);
        }
        ViewData["Seo"] = new SeoMeta("سلة المشتريات – أضواء بيروت", "سلة المشتريات في متجر أضواء بيروت.", NoIndex: true);
        return View(await cart.GetSummaryAsync(governorate, ct));
    }

    /// <summary>
    /// Add to cart from a plain link or GET form, with the same parameters as WooCommerce
    /// (/cart/add/?add-to-cart=ID&amp;quantity=N), so every existing button works without JavaScript.
    /// </summary>
    [HttpGet("add")]
    public async Task<IActionResult> Add([FromQuery(Name = "add-to-cart")] int productId, [FromQuery] int quantity = 1, CancellationToken ct = default)
    {
        NoIndex();
        var result = await cart.AddAsync(productId, quantity, ct);
        Flash(result.Message, result.Status is CartAddStatus.Added or CartAddStatus.LimitedToStock);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("update")]
    public async Task<IActionResult> Update(int productId, int quantity, string? governorate, CancellationToken ct)
    {
        await cart.UpdateQuantityAsync(productId, quantity, ct);
        return BackToCart(governorate);
    }

    [HttpPost("remove")]
    public async Task<IActionResult> Remove(int productId, string? governorate, CancellationToken ct)
    {
        await cart.RemoveAsync(productId, ct);
        Flash("تمت إزالة المنتج من السلة.", true);
        return BackToCart(governorate);
    }

    [HttpPost("coupon")]
    public async Task<IActionResult> ApplyCoupon(string? code, string? governorate, CancellationToken ct)
    {
        var problem = await cart.ApplyCouponAsync(code, ct);
        Flash(problem ?? "تم تطبيق رمز الخصم.", problem is null);
        return BackToCart(governorate);
    }

    [HttpPost("coupon/remove")]
    public async Task<IActionResult> RemoveCoupon(string? governorate, CancellationToken ct)
    {
        await cart.RemoveCouponAsync(ct);
        Flash("تمت إزالة رمز الخصم.", true);
        return BackToCart(governorate);
    }

    private IActionResult BackToCart(string? governorate) =>
        RedirectToAction(nameof(Index), governorate is not null && Jordan.Governorates.Contains(governorate) ? new { governorate } : null);

    private void Flash(string message, bool ok)
    {
        TempData["CartFlash"] = message;
        TempData["CartFlashOk"] = ok;
    }

    private void NoIndex() => Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
}
