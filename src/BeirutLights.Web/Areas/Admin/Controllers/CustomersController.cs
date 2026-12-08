using BeirutLights.Web.Areas.Admin.Models;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Areas.Admin.Controllers;

[Route("admin/customers")]
[Authorize(Policy = StaffRoles.CanManageOrders)]
public sealed class CustomersController(StoreDbContext db, UserManager<AppUser> users, AuditLog audit) : AdminControllerBase
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, CancellationToken ct)
    {
        Title("العملاء");
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var phone = Jordan.NormalizeMobile(term);
            query = query.Where(u => u.Email!.Contains(term) || (u.FullName != null && u.FullName.Contains(term)) || (phone != null && u.PhoneNumber == phone));
        }
        var list = await query.OrderByDescending(u => u.CreatedAt).Take(200).ToListAsync(ct);
        ViewData["Query"] = q;
        return View(await DescribeAsync(list, ct));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Details(string id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        Title(user.FullName ?? user.Email ?? "عميل");
        var orders = await db.Orders.AsNoTracking().Where(o => o.UserId == id).OrderByDescending(o => o.CreatedAt).ToListAsync(ct);
        var addresses = await db.Addresses.AsNoTracking().Where(a => a.UserId == id).OrderByDescending(a => a.IsDefault).ToListAsync(ct);
        return View(new CustomerDetailsModel(user, orders, addresses, IsLocked(user), [.. await users.GetRolesAsync(user)]));
    }

    /// <summary>Blocks or restores sign-in. Staff accounts can only be changed from the staff page by an admin.</summary>
    [HttpPost("{id}/lock")]
    public async Task<IActionResult> ToggleLock(string id, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if ((await users.GetRolesAsync(user)).Count > 0)
        {
            Flash("لا يمكن إيقاف حساب موظف من هنا.", ok: false);
            return RedirectToAction(nameof(Details), new { id });
        }

        var locked = IsLocked(user);
        await users.SetLockoutEnabledAsync(user, true);
        await users.SetLockoutEndDateAsync(user, locked ? null : DateTimeOffset.MaxValue);
        if (!locked) await users.UpdateSecurityStampAsync(user); // signed out everywhere within a minute
        await audit.WriteAsync(locked ? "customer.unlock" : "customer.lock", "Customer", user.Email, null, ct);
        Flash(locked ? "تمت إعادة تفعيل الحساب." : "تم إيقاف الحساب، وسيُسجَّل خروجه من كل الأجهزة خلال دقيقة.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet("export.csv")]
    public async Task<IActionResult> Export(CancellationToken ct)
    {
        var list = await DescribeAsync(await db.Users.AsNoTracking().OrderByDescending(u => u.CreatedAt).ToListAsync(ct), ct);
        await audit.WriteAsync("customer.export", "Customer", null, $"{list.Count} rows", ct);
        return Csv($"customers-{StoreTime.Now:yyyyMMdd-HHmm}.csv",
            ["الاسم", "البريد", "الهاتف", "تاريخ التسجيل", "الطلبات", "المشتريات", "موقوف"],
            list.Select(c => new object?[]
            {
                c.User.FullName, c.User.Email, c.User.PhoneNumber is { } p ? Jordan.FormatMobile(p) : null,
                c.User.CreatedAt.ToStore(), c.Orders, c.Spent, c.LockedOut ? "نعم" : "لا"
            }));
    }

    private async Task<List<CustomerListItem>> DescribeAsync(List<AppUser> list, CancellationToken ct)
    {
        var ids = list.Select(u => u.Id).ToList();
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.UserId != null && ids.Contains(o.UserId) && o.Status != OrderStatus.Cancelled)
            .Select(o => new { o.UserId, o.Total }).ToListAsync(ct);
        var staff = await (from ur in db.UserRoles
                           join r in db.Roles on ur.RoleId equals r.Id
                           where ids.Contains(ur.UserId)
                           select new { ur.UserId, r.Name }).ToListAsync(ct);
        return list.Select(u => new CustomerListItem(
            u,
            orders.Count(o => o.UserId == u.Id),
            orders.Where(o => o.UserId == u.Id).Sum(o => o.Total),
            IsLocked(u),
            staff.Where(s => s.UserId == u.Id).Select(s => s.Name!).ToList())).ToList();
    }

    private static bool IsLocked(AppUser u) => u.LockoutEnd is { } end && end > DateTimeOffset.UtcNow.AddYears(50);
}
