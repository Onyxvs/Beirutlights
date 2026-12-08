using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Controllers;

/// <summary>"طلباتي": the signed-in customer's order history, cancellation and reordering.</summary>
[Authorize]
[Route("account/orders")]
public class AccountOrdersController(OrderService orders, CartService cart, StoreDbContext db, UserManager<AppUser> users) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Seo"] = new SeoMeta("طلباتي – أضواء بيروت", "طلباتك في متجر أضواء بيروت.", NoIndex: true);
        return View(await orders.ListForUserAsync(users.GetUserId(User)!, ct));
    }

    [HttpPost("{number}/cancel")]
    public async Task<IActionResult> Cancel(string number, CancellationToken ct)
    {
        var problem = await orders.CancelByCustomerAsync(number, users.GetUserId(User)!, ct);
        if (problem == "الطلب غير موجود.") return NotFound();
        TempData["Flash"] = problem ?? $"تم إلغاء الطلب {number}.";
        return Redirect($"/orders/{number}/");
    }

    /// <summary>Puts the order's products back in the cart at today's prices (unavailable ones are skipped).</summary>
    [HttpPost("{number}/reorder")]
    public async Task<IActionResult> Reorder(string number, CancellationToken ct)
    {
        var userId = users.GetUserId(User);
        var order = await db.Orders.AsNoTracking().Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Number == number && o.UserId == userId, ct);
        if (order is null) return NotFound();

        var skipped = new List<string>();
        foreach (var item in order.Items)
        {
            var result = await cart.AddAsync(item.ProductId, item.Quantity, ct);
            if (result.Status is CartAddStatus.NotFound or CartAddStatus.Unavailable) skipped.Add(item.ProductName);
        }
        TempData["CartFlash"] = skipped.Count == 0
            ? "أضفنا منتجات الطلب إلى سلتك بأسعار اليوم."
            : $"أضفنا المنتجات المتوفرة إلى سلتك. غير متوفر حاليًا: {string.Join("، ", skipped)}.";
        TempData["CartFlashOk"] = skipped.Count < order.Items.Count;
        return RedirectToAction("Index", "Cart");
    }
}
