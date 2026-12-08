using Microsoft.AspNetCore.Identity;

namespace BeirutLights.Web.Services;

/// <summary>Arabic messages for the Identity errors a customer can actually trigger.</summary>
public sealed class ArabicIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => new() { Code = nameof(DefaultError), Description = "حدث خطأ غير متوقع. حاول مرة أخرى." };
    public override IdentityError ConcurrencyFailure() => new() { Code = nameof(ConcurrencyFailure), Description = "تم تعديل الحساب من مكان آخر. أعد تحميل الصفحة وحاول مرة أخرى." };
    public override IdentityError PasswordMismatch() => new() { Code = nameof(PasswordMismatch), Description = "كلمة المرور الحالية غير صحيحة." };
    public override IdentityError InvalidToken() => new() { Code = nameof(InvalidToken), Description = "انتهت صلاحية الرابط أو أنه غير صالح. اطلب رابطًا جديدًا." };
    public override IdentityError InvalidEmail(string? email) => new() { Code = nameof(InvalidEmail), Description = "البريد الإلكتروني غير صالح." };
    public override IdentityError InvalidUserName(string? userName) => new() { Code = nameof(InvalidUserName), Description = "البريد الإلكتروني غير صالح." };
    public override IdentityError DuplicateEmail(string email) => new() { Code = nameof(DuplicateEmail), Description = "هذا البريد الإلكتروني مسجّل لدينا بالفعل. سجّل الدخول أو استعد كلمة المرور." };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = "هذا البريد الإلكتروني مسجّل لدينا بالفعل. سجّل الدخول أو استعد كلمة المرور." };
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"يجب ألا تقل كلمة المرور عن {length} أحرف." };
    public override IdentityError PasswordRequiresDigit() => new() { Code = nameof(PasswordRequiresDigit), Description = "يجب أن تحتوي كلمة المرور على رقم واحد على الأقل." };
    public override IdentityError PasswordRequiresLower() => new() { Code = nameof(PasswordRequiresLower), Description = "يجب أن تحتوي كلمة المرور على حرف إنجليزي صغير." };
    public override IdentityError PasswordRequiresUpper() => new() { Code = nameof(PasswordRequiresUpper), Description = "يجب أن تحتوي كلمة المرور على حرف إنجليزي كبير." };
    public override IdentityError PasswordRequiresNonAlphanumeric() => new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "يجب أن تحتوي كلمة المرور على رمز واحد على الأقل." };
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"يجب أن تحتوي كلمة المرور على {uniqueChars} أحرف مختلفة على الأقل." };
    public override IdentityError UserLockoutNotEnabled() => new() { Code = nameof(UserLockoutNotEnabled), Description = "حدث خطأ غير متوقع. حاول مرة أخرى." };
}
