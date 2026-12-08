using System.Globalization;
using BeirutLights.Web.Data;
using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Areas.Admin.Controllers;

/// <summary>Store settings: delivery fees, free-delivery threshold, checkout rules. Admins only.</summary>
[Route("admin/settings")]
[Authorize(Policy = StaffRoles.CanManageSettings)]
public sealed class SettingsController(StoreDbContext db, CommerceSettingsStore store, IOptionsSnapshot<CommerceOptions> current, AuditLog audit) : AdminControllerBase
{
    [HttpGet("")]
    public IActionResult Index()
    {
        Title("الإعدادات");
        return View(EditableCommerceSettings.From(current.Value));
    }

    /// <summary>
    /// Fees are posted per governorate as fee[عمّان]=2.000 etc. and parsed as invariant numbers; blank uses the default fee.
    /// </summary>
    [HttpPost("")]
    public async Task<IActionResult> Save(
        string defaultFee, string? freeThreshold, bool isEstimate, Dictionary<string, string?>? fee,
        bool allowGuests, bool cashOnDelivery, List<string>? governorates, string? notifyEmail, int maxQuantity,
        CancellationToken ct)
    {
        var settings = EditableCommerceSettings.From(current.Value);
        if (!TryMoney(defaultFee, out var dflt)) ModelState.AddModelError("defaultFee", "أدخل رسوم التوصيل الافتراضية.");
        decimal? threshold = null;
        if (!string.IsNullOrWhiteSpace(freeThreshold))
        {
            if (TryMoney(freeThreshold, out var t)) threshold = t;
            else ModelState.AddModelError("freeThreshold", "أدخل مبلغًا صحيحًا أو اتركه فارغًا.");
        }
        var fees = new Dictionary<string, decimal>();
        foreach (var g in Jordan.Governorates)
        {
            var raw = fee?.GetValueOrDefault(g);
            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (TryMoney(raw, out var f)) fees[g] = f;
            else ModelState.AddModelError("fee", $"رسوم {g} غير صحيحة.");
        }
        var deliverTo = (governorates ?? []).Where(Jordan.Governorates.Contains).Distinct().ToList();
        if (deliverTo.Count == 0) ModelState.AddModelError("governorates", "اختر محافظة واحدة على الأقل للتوصيل.");
        if (!string.IsNullOrWhiteSpace(notifyEmail) && !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(notifyEmail.Trim()))
            ModelState.AddModelError("notifyEmail", "البريد الإلكتروني غير صالح.");
        if (maxQuantity is < 1 or > 1000) ModelState.AddModelError("maxQuantity", "الحد الأقصى للكمية بين 1 و 1000.");

        settings.Shipping = new ShippingOptions { DefaultFee = dflt, FreeShippingThreshold = threshold, IsEstimate = isEstimate, Fees = fees };
        settings.Checkout = new CheckoutOptions
        {
            AllowGuestCheckout = allowGuests,
            CashOnDelivery = cashOnDelivery,
            // All 12 selected = "everywhere" (stored empty so new rules default to all).
            DeliveryGovernorates = deliverTo.Count == Jordan.Governorates.Count ? [] : deliverTo,
            NotifyEmail = string.IsNullOrWhiteSpace(notifyEmail) ? null : notifyEmail.Trim()
        };
        settings.MaxQuantityPerLine = maxQuantity;
        Title("الإعدادات");
        if (!ModelState.IsValid) return View("Index", settings);

        await store.SaveAsync(db, settings, ct);
        await audit.WriteAsync("settings.update", "Settings", "commerce",
            $"default {dflt:0.000}, free ≥ {threshold?.ToString("0.000") ?? "—"}, fees {string.Join(", ", fees.Select(kv => $"{kv.Key} {kv.Value:0.000}"))}, guests {allowGuests}, cod {cashOnDelivery}, governorates {(deliverTo.Count == Jordan.Governorates.Count ? "all" : string.Join("/", deliverTo))}", ct);
        Flash("تم حفظ الإعدادات. تُطبَّق على الطلبات الجديدة فورًا.");
        return RedirectToAction(nameof(Index));
    }

    private static bool TryMoney(string? raw, out decimal value) =>
        decimal.TryParse((raw ?? "").Trim().Replace('٫', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value is >= 0 and <= 1000;
}
