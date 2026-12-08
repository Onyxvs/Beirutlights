using BeirutLights.Web.Data;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Areas.Admin.Controllers;

[Route("admin/audit")]
[Authorize(Policy = StaffRoles.CanManageSettings)]
public sealed class AuditController(StoreDbContext db) : AdminControllerBase
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, CancellationToken ct)
    {
        Title("سجل النشاط");
        var query = db.AuditLog.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(a => a.UserEmail.Contains(term) || a.Action.Contains(term) || (a.EntityId != null && a.EntityId.Contains(term)) || (a.Details != null && a.Details.Contains(term)));
        }
        ViewData["Query"] = q;
        return View(await query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Take(300).ToListAsync(ct));
    }
}
