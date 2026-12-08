using System.ComponentModel.DataAnnotations;
using BeirutLights.Web.Data;

namespace BeirutLights.Web.Models;

public sealed class RegisterInput
{
    [Required(ErrorMessage = "أدخل اسمك.")]
    [StringLength(150, ErrorMessage = "الاسم طويل جدًا.")]
    [Display(Name = "الاسم الكامل")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "أدخل بريدك الإلكتروني.")]
    [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صالح.")]
    [StringLength(256)]
    [Display(Name = "البريد الإلكتروني")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "أدخل رقم هاتفك.")]
    [Display(Name = "رقم الهاتف")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "أدخل كلمة المرور.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "يجب ألا تقل كلمة المرور عن 8 أحرف.")]
    [DataType(DataType.Password)]
    [Display(Name = "كلمة المرور")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "أعد كتابة كلمة المرور.")]
    [Compare(nameof(Password), ErrorMessage = "كلمتا المرور غير متطابقتين.")]
    [DataType(DataType.Password)]
    [Display(Name = "تأكيد كلمة المرور")]
    public string ConfirmPassword { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public sealed class LoginInput
{
    [Required(ErrorMessage = "أدخل بريدك الإلكتروني.")]
    [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صالح.")]
    [Display(Name = "البريد الإلكتروني")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "أدخل كلمة المرور.")]
    [DataType(DataType.Password)]
    [Display(Name = "كلمة المرور")]
    public string Password { get; set; } = "";

    [Display(Name = "تذكرني على هذا الجهاز")]
    public bool RememberMe { get; set; } = true;

    public string? ReturnUrl { get; set; }
}

public sealed class ProfileInput
{
    [Required(ErrorMessage = "أدخل اسمك.")]
    [StringLength(150, ErrorMessage = "الاسم طويل جدًا.")]
    [Display(Name = "الاسم الكامل")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "أدخل رقم هاتفك.")]
    [Display(Name = "رقم الهاتف")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "أدخل بريدك الإلكتروني.")]
    [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صالح.")]
    [StringLength(256)]
    [Display(Name = "البريد الإلكتروني")]
    public string Email { get; set; } = "";

    /// <summary>Required only when the email address changes.</summary>
    [DataType(DataType.Password)]
    [Display(Name = "كلمة المرور الحالية")]
    public string? CurrentPassword { get; set; }
}

public sealed class ChangePasswordInput
{
    [Required(ErrorMessage = "أدخل كلمة المرور الحالية.")]
    [DataType(DataType.Password)]
    [Display(Name = "كلمة المرور الحالية")]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "أدخل كلمة المرور الجديدة.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "يجب ألا تقل كلمة المرور عن 8 أحرف.")]
    [DataType(DataType.Password)]
    [Display(Name = "كلمة المرور الجديدة")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = "أعد كتابة كلمة المرور الجديدة.")]
    [Compare(nameof(NewPassword), ErrorMessage = "كلمتا المرور غير متطابقتين.")]
    [DataType(DataType.Password)]
    [Display(Name = "تأكيد كلمة المرور الجديدة")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class ForgotPasswordInput
{
    [Required(ErrorMessage = "أدخل بريدك الإلكتروني.")]
    [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صالح.")]
    [Display(Name = "البريد الإلكتروني")]
    public string Email { get; set; } = "";
}

public sealed class ResetPasswordInput
{
    [Required] public string Email { get; set; } = "";
    [Required] public string Code { get; set; } = "";

    [Required(ErrorMessage = "أدخل كلمة المرور الجديدة.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "يجب ألا تقل كلمة المرور عن 8 أحرف.")]
    [DataType(DataType.Password)]
    [Display(Name = "كلمة المرور الجديدة")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "أعد كتابة كلمة المرور الجديدة.")]
    [Compare(nameof(Password), ErrorMessage = "كلمتا المرور غير متطابقتين.")]
    [DataType(DataType.Password)]
    [Display(Name = "تأكيد كلمة المرور")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class AddressInput
{
    [Required(ErrorMessage = "اختر اسمًا للعنوان، مثل: المنزل.")]
    [StringLength(50, ErrorMessage = "اسم العنوان طويل جدًا.")]
    [Display(Name = "اسم العنوان")]
    public string Label { get; set; } = "المنزل";

    [Required(ErrorMessage = "أدخل اسم المستلم.")]
    [StringLength(150, ErrorMessage = "الاسم طويل جدًا.")]
    [Display(Name = "اسم المستلم")]
    public string RecipientName { get; set; } = "";

    [Required(ErrorMessage = "أدخل رقم هاتف المستلم.")]
    [Display(Name = "رقم الهاتف")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "اختر المحافظة.")]
    [Display(Name = "المحافظة")]
    public string Governorate { get; set; } = "عمّان";

    [Required(ErrorMessage = "أدخل المدينة أو المنطقة.")]
    [StringLength(100, ErrorMessage = "النص طويل جدًا.")]
    [Display(Name = "المدينة / المنطقة")]
    public string City { get; set; } = "";

    [Required(ErrorMessage = "أدخل اسم الشارع.")]
    [StringLength(200, ErrorMessage = "النص طويل جدًا.")]
    [Display(Name = "الشارع")]
    public string Street { get; set; } = "";

    [StringLength(100, ErrorMessage = "النص طويل جدًا.")]
    [Display(Name = "رقم البناية / الطابق")]
    public string? Building { get; set; }

    [StringLength(500, ErrorMessage = "النص طويل جدًا.")]
    [Display(Name = "تفاصيل إضافية")]
    public string? Details { get; set; }

    [Display(Name = "اجعله العنوان الافتراضي")]
    public bool IsDefault { get; set; }
}

public sealed record AccountOverviewModel(
    AppUser User, CustomerAddress? DefaultAddress, int AddressCount,
    IReadOnlyList<Order> RecentOrders, int OrderCount, int WishlistCount);

public sealed record AddressFormModel(AddressInput Input, int? Id);
