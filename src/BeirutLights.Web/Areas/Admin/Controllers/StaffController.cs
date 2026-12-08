using BeirutLights.Web.Areas.Admin.Models;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Areas.Admin.Controllers;

/// <summary>Who can use the admin and with which role. Admins only; the last admin can never be removed.</summary>
[Route("admin/staff")]
[Authorize(Policy = StaffRoles.CanManageSettings)]
public sealed class StaffController(UserManager<AppUser> users, AuditLog audit) : AdminControllerBase
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Title("فريق العمل");
        var staff = new List<StaffMember>();
        foreach (var role in StaffRoles.All)
            foreach (var user in await users.GetUsersInRoleAsync(role))
                if (staff.All(s => s.User.Id != user.Id)) staff.Add(new StaffMember(user, [.. await users.GetRolesAsync(user)]));
        return View(staff.OrderBy(s => s.User.Email).ToList());
    }

    /// <summary>Gives an existing account a staff role. The person signs up on the site themselves first.</summary>
    [HttpPost("grant")]
    public async Task<IActionResult> Grant(string email, string role, CancellationToken ct)
    {
        if (!StaffRoles.All.Contains(role)) return BadRequest();
        var user = string.IsNullOrWhiteSpace(email) ? null : await users.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            Flash("لا يوجد حساب بهذا البريد. اطلب من الشخص إنشاء حساب في الموقع أولًا.", ok: false);
            return RedirectToAction(nameof(Index));
        }
        foreach (var other in (await users.GetRolesAsync(user)).Where(r => r != role && StaffRoles.All.Contains(r)))
        {
            if (other == StaffRoles.Admin && !await CanLoseAdminAsync(user)) { Flash("لا يمكن إزالة آخر مدير للنظام.", ok: false); return RedirectToAction(nameof(Index)); }
            await users.RemoveFromRoleAsync(user, other);
        }
        if (!await users.IsInRoleAsync(user, role)) await users.AddToRoleAsync(user, role);
        await users.UpdateSecurityStampAsync(user); // new permissions apply at their next sign-in
        await audit.WriteAsync("staff.grant", "Staff", user.Email, role, ct);
        Flash($"أصبح {user.Email} «{StaffRoles.Label(role)}». تُطبّق الصلاحية بعد تسجيل دخوله من جديد.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id}/revoke")]
    public async Task<IActionResult> Revoke(string id, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (user.Id == users.GetUserId(User))
        {
            Flash("لا يمكنك إزالة صلاحياتك بنفسك.", ok: false);
            return RedirectToAction(nameof(Index));
        }
        var roles = (await users.GetRolesAsync(user)).Where(StaffRoles.All.Contains).ToList();
        if (roles.Contains(StaffRoles.Admin) && !await CanLoseAdminAsync(user))
        {
            Flash("لا يمكن إزالة آخر مدير للنظام.", ok: false);
            return RedirectToAction(nameof(Index));
        }
        await users.RemoveFromRolesAsync(user, roles);
        await users.UpdateSecurityStampAsync(user); // loses admin access within a minute (security stamp check)
        await audit.WriteAsync("staff.revoke", "Staff", user.Email, string.Join(",", roles), ct);
        Flash($"تمت إزالة صلاحيات {user.Email}.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> CanLoseAdminAsync(AppUser user) =>
        (await users.GetUsersInRoleAsync(StaffRoles.Admin)).Any(u => u.Id != user.Id);
}
