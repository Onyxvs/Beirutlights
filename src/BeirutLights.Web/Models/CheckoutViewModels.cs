using System.ComponentModel.DataAnnotations;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services;

namespace BeirutLights.Web.Models;

public sealed class CheckoutInput
{
    [Required(ErrorMessage = "أدخل اسمك.")]
    [StringLength(150, ErrorMessage = "الاسم طويل جدًا.")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "أدخل بريدك الإلكتروني لنرسل لك تأكيد الطلب.")]
    [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صالح.")]
    [StringLength(256)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "أدخل رقم هاتفك للتواصل بخصوص التوصيل.")]
    public string Phone { get; set; } = "";

    /// <summary>A saved address of the signed-in customer; when set, the address fields below are ignored.</summary>
    public int? AddressId { get; set; }

    // Address fields are validated in the controller (only required when no saved address is chosen).
    public string? Governorate { get; set; }
    [StringLength(100, ErrorMessage = "النص طويل جدًا.")] public string? City { get; set; }
    [StringLength(200, ErrorMessage = "النص طويل جدًا.")] public string? Street { get; set; }
    [StringLength(100, ErrorMessage = "النص طويل جدًا.")] public string? Building { get; set; }
    [StringLength(500, ErrorMessage = "النص طويل جدًا.")] public string? AddressDetails { get; set; }
    public bool SaveAddress { get; set; } = true;

    [StringLength(1000, ErrorMessage = "الملاحظات طويلة جدًا.")]
    public string? Note { get; set; }

    public string PaymentMethod { get; set; } = "cod";

    /// <summary>
    /// The total the customer was shown; the order is only placed if it still matches. Posted as invariant text
    /// ("30.000") and parsed explicitly, so the server's regional settings can't change its meaning.
    /// </summary>
    public string? ExpectedTotal { get; set; }

    public decimal? ExpectedTotalValue =>
        decimal.TryParse(ExpectedTotal, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
}

public sealed record CheckoutViewModel(
    CheckoutInput Input,
    CartSummary Summary,
    IReadOnlyList<CustomerAddress> SavedAddresses,
    IReadOnlyList<string> Governorates,
    bool SignedIn,
    string? Problem);
