using BeirutLights.Web.Areas.Admin.Models;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Areas.Admin.Controllers;

[Route("admin/coupons")]
[Authorize(Policy = StaffRoles.CanManageCatalog)]
public sealed class CouponsController(StoreDbContext db, AuditLog audit) : AdminControllerBase
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Title("رموز الخصم");
        return View(await db.Coupons.AsNoTracking().OrderByDescending(c => c.IsActive).ThenByDescending(c => c.CreatedAt).ToListAsync(ct));
    }

    [HttpGet("new")]
    public IActionResult New()
    {
        Title("رمز خصم جديد");
        return View("Form", (new CouponInput(), (int?)null, 0));
    }

    [HttpPost("new")]
    public async Task<IActionResult> Create(CouponInput input, CancellationToken ct)
    {
        Title("رمز خصم جديد");
        if (!await ValidateAsync(input, null, ct)) return View("Form", (input, (int?)null, 0));
        var coupon = new Coupon { Code = "" };
        Apply(coupon, input);
        db.Coupons.Add(coupon);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("coupon.create", "Coupon", coupon.Code, Describe(coupon), ct);
        Flash($"تمت إضافة الرمز {coupon.Code}.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var c = await db.Coupons.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return NotFound();
        Title(c.Code);
        return View("Form", (new CouponInput
        {
            Code = c.Code, Description = c.Description, Type = c.Type, Amount = c.Amount, MinimumSubtotal = c.MinimumSubtotal,
            StartsAt = c.StartsAt?.ToStore(), ExpiresAt = c.ExpiresAt?.ToStore(), UsageLimit = c.UsageLimit, IsActive = c.IsActive
        }, (int?)id, c.UsedCount));
    }

    [HttpPost("{id:int}")]
    public async Task<IActionResult> Update(int id, CouponInput input, CancellationToken ct)
    {
        var c = await db.Coupons.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return NotFound();
        Title(c.Code);
        if (!await ValidateAsync(input, id, ct)) return View("Form", (input, (int?)id, c.UsedCount));
        Apply(c, input);
        audit.Add("coupon.update", "Coupon", c.Code, Describe(c));
        await db.SaveChangesAsync(ct);
        Flash($"تم حفظ الرمز {c.Code}.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> ValidateAsync(CouponInput input, int? id, CancellationToken ct)
    {
        var code = CartService.NormalizeCode(input.Code);
        if (await db.Coupons.AnyAsync(c => c.Code == code && c.Id != id, ct)) ModelState.AddModelError(nameof(input.Code), "هذا الرمز مستخدم.");
        if (input.Type == CouponType.Percent && (input.Amount <= 0 || input.Amount > 100)) ModelState.AddModelError(nameof(input.Amount), "النسبة بين 1 و 100.");
        if (input.Type == CouponType.FixedAmount && input.Amount <= 0) ModelState.AddModelError(nameof(input.Amount), "أدخل قيمة الخصم.");
        if (input.StartsAt is { } s && input.ExpiresAt is { } e && e <= s) ModelState.AddModelError(nameof(input.ExpiresAt), "تاريخ الانتهاء يجب أن يكون بعد تاريخ البدء.");
        return ModelState.IsValid;
    }

    /// <summary>Dates are entered in Jordan time and stored as UTC.</summary>
    private static void Apply(Coupon c, CouponInput i)
    {
        c.Code = CartService.NormalizeCode(i.Code);
        c.Description = string.IsNullOrWhiteSpace(i.Description) ? null : i.Description.Trim();
        c.Type = i.Type;
        c.Amount = i.Type == CouponType.FreeShipping ? 0 : i.Amount;
        c.MinimumSubtotal = i.MinimumSubtotal is > 0 ? i.MinimumSubtotal : null;
        c.StartsAt = i.StartsAt is { } s ? StoreTime.FromStore(s) : null;
        c.ExpiresAt = i.ExpiresAt is { } e ? StoreTime.FromStore(e) : null;
        c.UsageLimit = i.UsageLimit;
        c.IsActive = i.IsActive;
    }

    private static string Describe(Coupon c) => $"{c.Type} {c.Amount:0.###}, min {c.MinimumSubtotal:0.###}, limit {c.UsageLimit}, active {c.IsActive}";
}
