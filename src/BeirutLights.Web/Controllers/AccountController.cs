using System.Text;
using System.Text.Encodings.Web;
using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Controllers;

/// <summary>Customer accounts: sign-up, sign-in, profile, password and saved delivery addresses.</summary>
[Authorize]
[Route("account")]
public class AccountController(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    StoreDbContext db,
    IEmailSender email,
    CartService cart,
    IConfiguration configuration,
    ILogger<AccountController> logger) : Controller
{
    public const int MaxAddresses = 10;
    private const string InvalidPhone = "أدخل رقم هاتف أردني صحيح، مثل 0791234567.";

    // ---------------------------------------------------------------- overview

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Challenge();
        var addresses = await db.Addresses.AsNoTracking().Where(a => a.UserId == user.Id).ToListAsync(ct);
        var orders = db.Orders.AsNoTracking().Where(o => o.UserId == user.Id);
        var recent = await orders.Include(o => o.Items).OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id).Take(3).ToListAsync(ct);
        var wishlistCount = await db.WishlistItems.CountAsync(w => w.UserId == user.Id && w.Product.IsPublished, ct);
        Seo("حسابي");
        return View(new AccountOverviewModel(
            user, addresses.FirstOrDefault(a => a.IsDefault) ?? addresses.FirstOrDefault(), addresses.Count,
            recent, await orders.CountAsync(ct), wishlistCount));
    }

    // ---------------------------------------------------------------- register / sign in / sign out

    [AllowAnonymous, HttpGet("register")]
    public IActionResult Register(string? returnUrl = null)
    {
        if (signIn.IsSignedIn(User)) return RedirectToLocal(returnUrl);
        Seo("إنشاء حساب");
        return View(new RegisterInput { ReturnUrl = returnUrl });
    }

    [AllowAnonymous, HttpPost("register"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(RegisterInput input)
    {
        Seo("إنشاء حساب");
        var phone = Jordan.NormalizeMobile(input.Phone);
        if (phone is null) ModelState.AddModelError(nameof(input.Phone), InvalidPhone);
        if (!ModelState.IsValid) return View(input);

        var user = new AppUser
        {
            UserName = input.Email.Trim(),
            Email = input.Email.Trim(),
            FullName = input.FullName.Trim(),
            PhoneNumber = phone,
            LastSignInAt = DateTime.UtcNow
        };
        var result = await users.CreateAsync(user, input.Password);
        if (!result.Succeeded)
        {
            AddErrors(result, emailField: nameof(input.Email), passwordField: nameof(input.Password));
            return View(input);
        }

        logger.LogInformation("Customer account created: {UserId}", user.Id);
        await signIn.SignInAsync(user, isPersistent: true);
        await cart.MergeAnonymousCartAsync(user.Id);
        TempData["Flash"] = "أهلًا بك! تم إنشاء حسابك.";
        return RedirectToLocal(input.ReturnUrl);
    }

    [AllowAnonymous, HttpGet("login")]
    public IActionResult Login(string? returnUrl = null)
    {
        if (signIn.IsSignedIn(User)) return RedirectToLocal(returnUrl);
        Seo("تسجيل الدخول");
        return View(new LoginInput { ReturnUrl = returnUrl });
    }

    [AllowAnonymous, HttpPost("login"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(LoginInput input)
    {
        Seo("تسجيل الدخول");
        if (!ModelState.IsValid) return View(input);

        var user = await users.FindByEmailAsync(input.Email.Trim());
        var result = user is null
            ? Microsoft.AspNetCore.Identity.SignInResult.Failed
            : await signIn.PasswordSignInAsync(user, input.Password, input.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            user!.LastSignInAt = DateTime.UtcNow;
            await users.UpdateAsync(user);
            await cart.MergeAnonymousCartAsync(user.Id);
            return RedirectToLocal(input.ReturnUrl);
        }

        // One message for unknown email and wrong password, so the form can't be used to discover accounts.
        ModelState.AddModelError("", !result.IsLockedOut
            ? "البريد الإلكتروني أو كلمة المرور غير صحيحة."
            : user!.LockoutEnd > DateTimeOffset.UtcNow.AddYears(50)
                ? "تم إيقاف هذا الحساب. تواصل معنا للمساعدة."  // suspended by the store
                : "تم إيقاف تسجيل الدخول مؤقتًا بعد عدة محاولات خاطئة. حاول مرة أخرى بعد 15 دقيقة أو استعد كلمة المرور.");
        return View(input);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return Redirect("/");
    }

    // ---------------------------------------------------------------- first admin bootstrap (no shell access needed)
    // Only works while no account has the Admin role. Open /account/bootstrap-admin/ after signing up.
    [Authorize, HttpGet("bootstrap-admin")]
    public async Task<IActionResult> BootstrapAdmin()
    {
        var configuredToken = configuration["Admin:BootstrapToken"];
        if (!string.IsNullOrWhiteSpace(configuredToken))
        {
            var supplied = Request.Query["token"].ToString();
            if (!string.Equals(supplied, configuredToken, StringComparison.Ordinal))
                return NotFound();
        }

        var admins = await users.GetUsersInRoleAsync(StaffRoles.Admin);
        if (admins.Count > 0) return NotFound();

        var user = await CurrentUserAsync();
        if (user is null) return Challenge();

        // Re-check to close the race window between the two reads.
        admins = await users.GetUsersInRoleAsync(StaffRoles.Admin);
        if (admins.Count > 0) return NotFound();

        var result = await users.AddToRoleAsync(user, StaffRoles.Admin);
        if (!result.Succeeded)
        {
            TempData["Flash"] = string.Join(" ", result.Errors.Select(e => e.Description));
            return Redirect("/");
        }
        await users.UpdateSecurityStampAsync(user);
        await signIn.RefreshSignInAsync(user);
        TempData["Flash"] = "تم منحك صلاحيات مدير النظام. يمكنك الآن فتح /admin/.";
        return Redirect("/admin/");
    }

    [AllowAnonymous, HttpGet("access-denied")]
    public IActionResult AccessDenied()
    {
        Seo("غير مسموح");
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    // ---------------------------------------------------------------- password reset

    [AllowAnonymous, HttpGet("forgot-password")]
    public IActionResult ForgotPassword()
    {
        Seo("استعادة كلمة المرور");
        ViewBag.CanSend = email.CanSend;
        return View(new ForgotPasswordInput());
    }

    [AllowAnonymous, HttpPost("forgot-password"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordInput input, CancellationToken ct)
    {
        Seo("استعادة كلمة المرور");
        ViewBag.CanSend = email.CanSend;
        if (!email.CanSend) return View(input);
        if (!ModelState.IsValid) return View(input);

        var user = await users.FindByEmailAsync(input.Email.Trim());
        if (user is not null)
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var link = Url.Action(nameof(ResetPassword), "Account", new { email = user.Email, code }, Request.Scheme)!;
            var name = EmailHtml.Encoder.Encode(user.FullName ?? "");
            await email.SendAsync(user.Email!, "استعادة كلمة المرور – أضواء بيروت",
                $"""
                <div dir="rtl" style="font-family:Tahoma,Arial,sans-serif;font-size:15px;line-height:1.8">
                <p>مرحبًا {name}،</p>
                <p>طلبت إعادة تعيين كلمة المرور لحسابك في أضواء بيروت. اضغط على الرابط التالي لاختيار كلمة مرور جديدة (صالح لمدة 3 ساعات):</p>
                <p><a href="{EmailHtml.Encoder.Encode(link)}">إعادة تعيين كلمة المرور</a></p>
                <p>إن لم تطلب ذلك، تجاهل هذه الرسالة؛ كلمة مرورك لن تتغير.</p>
                </div>
                """, ct);
        }
        // Same answer whether or not the address is registered.
        return RedirectToAction(nameof(ForgotPasswordSent));
    }

    [AllowAnonymous, HttpGet("forgot-password/sent")]
    public IActionResult ForgotPasswordSent()
    {
        Seo("تحقق من بريدك");
        return View();
    }

    [AllowAnonymous, HttpGet("reset-password")]
    public IActionResult ResetPassword(string? email, string? code)
    {
        Seo("كلمة مرور جديدة");
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(code)) return RedirectToAction(nameof(ForgotPassword));
        return View(new ResetPasswordInput { Email = email, Code = code });
    }

    [AllowAnonymous, HttpPost("reset-password"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(ResetPasswordInput input)
    {
        Seo("كلمة مرور جديدة");
        if (!ModelState.IsValid) return View(input);

        var user = await users.FindByEmailAsync(input.Email);
        string token;
        try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(input.Code)); }
        catch (FormatException) { token = ""; }

        var result = user is null
            ? IdentityResult.Failed(users.ErrorDescriber.InvalidToken())
            : await users.ResetPasswordAsync(user, token, input.Password);
        if (!result.Succeeded)
        {
            AddErrors(result, passwordField: nameof(input.Password));
            return View(input);
        }

        await users.SetLockoutEndDateAsync(user!, null);
        TempData["Flash"] = "تم تغيير كلمة المرور. سجّل الدخول بكلمة المرور الجديدة.";
        return RedirectToAction(nameof(Login));
    }

    // ---------------------------------------------------------------- profile & password

    [HttpGet("profile")]
    public async Task<IActionResult> Profile()
    {
        var user = await CurrentUserAsync();
        if (user is null) return Challenge();
        Seo("بياناتي");
        return View(new ProfileInput
        {
            FullName = user.FullName ?? "",
            Email = user.Email ?? "",
            Phone = user.PhoneNumber is { } p ? Jordan.FormatMobile(p) : ""
        });
    }

    [HttpPost("profile")]
    public async Task<IActionResult> Profile(ProfileInput input)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Challenge();
        Seo("بياناتي");

        var phone = Jordan.NormalizeMobile(input.Phone);
        if (phone is null) ModelState.AddModelError(nameof(input.Phone), InvalidPhone);

        var newEmail = input.Email.Trim();
        var emailChanged = !string.Equals(newEmail, user.Email, StringComparison.OrdinalIgnoreCase);
        if (emailChanged && (string.IsNullOrEmpty(input.CurrentPassword) || !await users.CheckPasswordAsync(user, input.CurrentPassword)))
            ModelState.AddModelError(nameof(input.CurrentPassword), "أدخل كلمة المرور الحالية لتغيير البريد الإلكتروني.");
        if (!ModelState.IsValid) return View(input);

        if (emailChanged)
        {
            var result = await users.SetEmailAsync(user, newEmail);
            if (result.Succeeded) result = await users.SetUserNameAsync(user, newEmail);
            if (!result.Succeeded)
            {
                AddErrors(result, emailField: nameof(input.Email));
                return View(input);
            }
        }

        user.FullName = input.FullName.Trim();
        user.PhoneNumber = phone;
        await users.UpdateAsync(user);
        await signIn.RefreshSignInAsync(user);

        TempData["Flash"] = "تم حفظ بياناتك.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet("password")]
    public IActionResult ChangePassword()
    {
        Seo("تغيير كلمة المرور");
        return View(new ChangePasswordInput());
    }

    [HttpPost("password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordInput input)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Challenge();
        Seo("تغيير كلمة المرور");
        if (!ModelState.IsValid) return View(input);

        var result = await users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(error.Code == nameof(IdentityErrorDescriber.PasswordMismatch) ? nameof(input.CurrentPassword) : nameof(input.NewPassword), error.Description);
            return View(input);
        }

        await signIn.RefreshSignInAsync(user);
        TempData["Flash"] = "تم تغيير كلمة المرور.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------------------------------------------------------- addresses

    [HttpGet("addresses")]
    public async Task<IActionResult> Addresses(CancellationToken ct)
    {
        var userId = users.GetUserId(User)!;
        Seo("عناويني");
        var list = await db.Addresses.AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id)
            .ToListAsync(ct);
        return View(list);
    }

    [HttpGet("addresses/new")]
    public async Task<IActionResult> NewAddress(CancellationToken ct)
    {
        var userId = users.GetUserId(User)!;
        if (await db.Addresses.CountAsync(a => a.UserId == userId, ct) >= MaxAddresses)
        {
            TempData["Flash"] = $"يمكنك حفظ {MaxAddresses} عناوين كحد أقصى. احذف عنوانًا لإضافة آخر.";
            return RedirectToAction(nameof(Addresses));
        }
        var user = await CurrentUserAsync();
        Seo("عنوان جديد");
        return View("AddressForm", new AddressFormModel(new AddressInput
        {
            RecipientName = user?.FullName ?? "",
            Phone = user?.PhoneNumber is { } p ? Jordan.FormatMobile(p) : ""
        }, null));
    }

    [HttpPost("addresses/new")]
    public async Task<IActionResult> NewAddress(AddressInput input, CancellationToken ct)
    {
        var userId = users.GetUserId(User)!;
        Seo("عنوان جديد");
        var phone = ValidateAddress(input);
        var count = await db.Addresses.CountAsync(a => a.UserId == userId, ct);
        if (count >= MaxAddresses) ModelState.AddModelError("", $"يمكنك حفظ {MaxAddresses} عناوين كحد أقصى.");
        if (!ModelState.IsValid) return View("AddressForm", new AddressFormModel(input, null));

        var address = new CustomerAddress
        {
            UserId = userId, Label = "", RecipientName = "", Phone = "", Governorate = "", City = "", Street = ""
        };
        Apply(address, input, phone!);
        db.Addresses.Add(address);
        if (input.IsDefault || count == 0) await MakeDefaultAsync(userId, address, ct);
        await db.SaveChangesAsync(ct);

        TempData["Flash"] = "تمت إضافة العنوان.";
        return RedirectToAction(nameof(Addresses));
    }

    [HttpGet("addresses/{id:int}/edit")]
    public async Task<IActionResult> EditAddress(int id, CancellationToken ct)
    {
        var address = await OwnAddressAsync(id, ct);
        if (address is null) return NotFound();
        Seo("تعديل العنوان");
        return View("AddressForm", new AddressFormModel(new AddressInput
        {
            Label = address.Label, RecipientName = address.RecipientName, Phone = Jordan.FormatMobile(address.Phone),
            Governorate = address.Governorate, City = address.City, Street = address.Street,
            Building = address.Building, Details = address.Details, IsDefault = address.IsDefault
        }, id));
    }

    [HttpPost("addresses/{id:int}/edit")]
    public async Task<IActionResult> EditAddress(int id, AddressInput input, CancellationToken ct)
    {
        var address = await OwnAddressAsync(id, ct);
        if (address is null) return NotFound();
        Seo("تعديل العنوان");
        var phone = ValidateAddress(input);
        if (!ModelState.IsValid) return View("AddressForm", new AddressFormModel(input, id));

        Apply(address, input, phone!);
        if (input.IsDefault && !address.IsDefault) await MakeDefaultAsync(address.UserId, address, ct);
        await db.SaveChangesAsync(ct);

        TempData["Flash"] = "تم حفظ العنوان.";
        return RedirectToAction(nameof(Addresses));
    }

    [HttpPost("addresses/{id:int}/default")]
    public async Task<IActionResult> SetDefaultAddress(int id, CancellationToken ct)
    {
        var address = await OwnAddressAsync(id, ct);
        if (address is null) return NotFound();
        await MakeDefaultAsync(address.UserId, address, ct);
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "تم تعيين العنوان الافتراضي.";
        return RedirectToAction(nameof(Addresses));
    }

    [HttpPost("addresses/{id:int}/delete")]
    public async Task<IActionResult> DeleteAddress(int id, CancellationToken ct)
    {
        var address = await OwnAddressAsync(id, ct);
        if (address is null) return NotFound();
        db.Addresses.Remove(address);
        if (address.IsDefault)
        {
            var next = await db.Addresses.Where(a => a.UserId == address.UserId && a.Id != id).OrderBy(a => a.Id).FirstOrDefaultAsync(ct);
            if (next is not null) next.IsDefault = true;
        }
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "تم حذف العنوان.";
        return RedirectToAction(nameof(Addresses));
    }

    // ---------------------------------------------------------------- helpers

    private Task<AppUser?> CurrentUserAsync() => users.GetUserAsync(User);

    /// <summary>Only the signed-in customer's own addresses are ever loaded.</summary>
    private Task<CustomerAddress?> OwnAddressAsync(int id, CancellationToken ct)
    {
        var userId = users.GetUserId(User);
        return db.Addresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId, ct);
    }

    private string? ValidateAddress(AddressInput input)
    {
        var phone = Jordan.NormalizeMobile(input.Phone);
        if (phone is null) ModelState.AddModelError(nameof(input.Phone), InvalidPhone);
        if (!Jordan.Governorates.Contains(input.Governorate)) ModelState.AddModelError(nameof(input.Governorate), "اختر المحافظة من القائمة.");
        return phone;
    }

    private static void Apply(CustomerAddress a, AddressInput input, string phone)
    {
        a.Label = input.Label.Trim();
        a.RecipientName = input.RecipientName.Trim();
        a.Phone = phone;
        a.Governorate = input.Governorate;
        a.City = input.City.Trim();
        a.Street = input.Street.Trim();
        a.Building = string.IsNullOrWhiteSpace(input.Building) ? null : input.Building.Trim();
        a.Details = string.IsNullOrWhiteSpace(input.Details) ? null : input.Details.Trim();
        a.UpdatedAt = DateTime.UtcNow;
    }

    private async Task MakeDefaultAsync(string userId, CustomerAddress address, CancellationToken ct)
    {
        var others = await db.Addresses.Where(a => a.UserId == userId && a.IsDefault && a.Id != address.Id).ToListAsync(ct);
        others.ForEach(a => a.IsDefault = false);
        address.IsDefault = true;
    }

    private IActionResult RedirectToLocal(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));

    private void AddErrors(IdentityResult result, string? emailField = null, string? passwordField = null)
    {
        foreach (var error in result.Errors)
        {
            var field = error.Code switch
            {
                nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)
                    or nameof(IdentityErrorDescriber.InvalidEmail) or nameof(IdentityErrorDescriber.InvalidUserName) => emailField,
                _ when error.Code.StartsWith("Password") => passwordField,
                _ => null
            };
            ModelState.AddModelError(field ?? "", error.Description);
        }
    }

    private void Seo(string title) =>
        ViewData["Seo"] = new SeoMeta($"{title} – أضواء بيروت", "حسابك في متجر أضواء بيروت للمناديل الورقية الفاخرة.", NoIndex: true);
}
