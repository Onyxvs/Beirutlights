using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Controllers;

/// <summary>Checkout: contact, delivery address, payment (cash on delivery), review and place the order.</summary>
[Route("checkout")]
public class CheckoutController(
    CartService cart,
    OrderService orders,
    StoreDbContext db,
    UserManager<AppUser> users,
    IOptionsSnapshot<CommerceOptions> commerce) : Controller
{
    private const string InvalidPhone = "أدخل رقم هاتف أردني صحيح، مثل 0791234567.";
    private CheckoutOptions Options => commerce.Value.Checkout;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!commerce.Value.NativeCart) return NotFound();
        var userId = users.GetUserId(User);
        if (userId is null && !Options.AllowGuestCheckout)
            return Challenge(); // → sign-in page, then back here

        var input = new CheckoutInput();
        var saved = await SavedAddressesAsync(userId, ct);
        if (userId is not null && await users.GetUserAsync(User) is { } user)
        {
            input.FullName = user.FullName ?? "";
            input.Email = user.Email ?? "";
            input.Phone = user.PhoneNumber is { } p ? Jordan.FormatMobile(p) : "";
            input.AddressId = (saved.FirstOrDefault(a => a.IsDefault) ?? saved.FirstOrDefault())?.Id;
        }

        var governorate = SelectedGovernorate(input, saved);
        var summary = await cart.GetSummaryAsync(governorate, ct);
        if (summary.IsEmpty) return RedirectToAction("Index", "Cart");
        input.ExpectedTotal = Invariant(summary.Total.Amount);
        return Page(input, summary, saved, null);
    }

    [HttpPost(""), EnableRateLimiting("auth")]
    public async Task<IActionResult> Place(CheckoutInput input, CancellationToken ct)
    {
        if (!commerce.Value.NativeCart) return NotFound();
        var userId = users.GetUserId(User);
        if (userId is null && !Options.AllowGuestCheckout) return Challenge();

        var saved = await SavedAddressesAsync(userId, ct);
        var phone = Jordan.NormalizeMobile(input.Phone);
        if (phone is null) ModelState.AddModelError(nameof(input.Phone), InvalidPhone);
        if (input.PaymentMethod != "cod" || !Options.CashOnDelivery)
            ModelState.AddModelError(nameof(input.PaymentMethod), "اختر طريقة الدفع.");

        // Resolve the delivery address: one of the customer's own saved addresses, or the typed one.
        CustomerAddress? chosen = null;
        if (input.AddressId is { } addressId)
        {
            chosen = saved.FirstOrDefault(a => a.Id == addressId);
            if (chosen is null) ModelState.AddModelError(nameof(input.AddressId), "اختر عنوانًا من عناوينك أو أدخل عنوانًا جديدًا.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(input.Governorate) || !Options.EffectiveGovernorates.Contains(input.Governorate))
                ModelState.AddModelError(nameof(input.Governorate), "اختر محافظة التوصيل.");
            if (string.IsNullOrWhiteSpace(input.City)) ModelState.AddModelError(nameof(input.City), "أدخل المدينة أو المنطقة.");
            if (string.IsNullOrWhiteSpace(input.Street)) ModelState.AddModelError(nameof(input.Street), "أدخل اسم الشارع.");
        }
        if (chosen is not null && !Options.EffectiveGovernorates.Contains(chosen.Governorate))
            ModelState.AddModelError(nameof(input.AddressId), "لا نوصل إلى محافظة هذا العنوان حاليًا.");

        var governorate = chosen?.Governorate ?? input.Governorate;
        if (!ModelState.IsValid)
            return Page(input, await cart.GetSummaryAsync(governorate, ct), saved, null);

        var request = new CheckoutRequest(
            CustomerName: input.FullName.Trim(),
            Email: input.Email.Trim(),
            Phone: phone!,
            Governorate: governorate!,
            City: (chosen?.City ?? input.City!).Trim(),
            Street: (chosen?.Street ?? input.Street!).Trim(),
            Building: Clean(chosen is null ? input.Building : chosen.Building),
            AddressDetails: Clean(chosen is null ? input.AddressDetails : chosen.Details),
            Note: Clean(input.Note),
            PaymentMethod: PaymentMethod.CashOnDelivery,
            ExpectedTotal: input.ExpectedTotalValue ?? -1m, // unparseable → treated as a changed total
            SaveAddress: chosen is null && input.SaveAddress);

        var result = await orders.PlaceOrderAsync(request, userId, ct);
        if (!result.Succeeded)
        {
            if (result.Problem == PlaceOrderProblem.EmptyCart) return RedirectToAction("Index", "Cart");
            var summary = await cart.GetSummaryAsync(governorate, ct);
            input.ExpectedTotal = Invariant(summary.Total.Amount); // the next submit confirms the updated total
            return Page(input, summary, saved, result.Message);
        }

        var order = result.Order!;
        return RedirectToAction("Details", "Orders", new { number = order.Number, key = order.AccessKey.ToString("N"), placed = 1 });
    }

    private IActionResult Page(CheckoutInput input, CartSummary summary, IReadOnlyList<CustomerAddress> saved, string? problem)
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        ViewData["Seo"] = new SeoMeta("إتمام الطلب – أضواء بيروت", "إتمام الطلب من متجر أضواء بيروت.", NoIndex: true);
        return View("Index", new CheckoutViewModel(input, summary, saved, Options.EffectiveGovernorates, users.GetUserId(User) is not null, problem));
    }

    private async Task<IReadOnlyList<CustomerAddress>> SavedAddressesAsync(string? userId, CancellationToken ct) =>
        userId is null
            ? []
            : await db.Addresses.AsNoTracking().Where(a => a.UserId == userId)
                .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id).ToListAsync(ct);

    private static string? SelectedGovernorate(CheckoutInput input, IReadOnlyList<CustomerAddress> saved) =>
        input.AddressId is { } id ? saved.FirstOrDefault(a => a.Id == id)?.Governorate : input.Governorate;

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string Invariant(decimal v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
}
