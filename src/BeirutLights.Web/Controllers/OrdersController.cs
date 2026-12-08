using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BeirutLights.Web.Controllers;

/// <summary>Order pages: visible to the signed-in owner, or to anyone with the order's private link (guests).</summary>
[Route("orders")]
public class OrdersController(OrderService orders, UserManager<AppUser> users) : Controller
{
    [HttpGet("{number}")]
    public async Task<IActionResult> Details(string number, string? key, int? placed, CancellationToken ct)
    {
        Guid? accessKey = Guid.TryParse(key, out var k) ? k : null;
        var order = await orders.FindForViewerAsync(number, accessKey, users.GetUserId(User), ct);
        if (order is null) return NotFound(); // same answer for "doesn't exist" and "not yours"

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        ViewData["Seo"] = new SeoMeta($"الطلب {order.Number} – أضواء بيروت", "تفاصيل طلبك من أضواء بيروت.", NoIndex: true);
        ViewData["JustPlaced"] = placed == 1;
        ViewData["ShareLink"] = $"{Request.Scheme}://{Request.Host}/orders/{order.Number}/?key={order.AccessKey:N}";
        return View(order);
    }
}
