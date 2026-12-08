using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BeirutLights.Web.Controllers;

/// <summary>"الإشعارات": order updates for the signed-in customer. Opening the page marks them read.</summary>
[Authorize]
[Route("account/notifications")]
public class NotificationsController(NotificationService notifications, UserManager<AppUser> users) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Seo"] = new SeoMeta("الإشعارات – أضواء بيروت", "إشعارات حسابك في أضواء بيروت.", NoIndex: true);
        return View(await notifications.ListAndMarkReadAsync(users.GetUserId(User)!, 50, ct));
    }
}
