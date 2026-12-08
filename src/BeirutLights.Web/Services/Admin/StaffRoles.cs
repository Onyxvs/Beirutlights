using BeirutLights.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace BeirutLights.Web.Services.Admin;

/// <summary>Staff roles and what each may do in the admin.</summary>
public static class StaffRoles
{
    public const string Admin = "Admin";       // everything, incl. settings, staff and the audit log
    public const string Manager = "Manager";   // catalog, orders, customers, coupons
    public const string Support = "Support";   // orders and customers

    public static readonly string[] All = [Admin, Manager, Support];

    public static string Label(string role) => role switch
    {
        Admin => "مدير النظام",
        Manager => "مدير المتجر",
        Support => "خدمة العملاء",
        _ => role
    };

    // Authorization policies
    public const string AnyStaff = "Staff";
    public const string CanManageOrders = "Orders";
    public const string CanManageCatalog = "Catalog";
    public const string CanManageSettings = "Settings";

    public static void AddPolicies(AuthorizationOptions o)
    {
        o.AddPolicy(AnyStaff, p => p.RequireRole(Admin, Manager, Support));
        o.AddPolicy(CanManageOrders, p => p.RequireRole(Admin, Manager, Support));
        o.AddPolicy(CanManageCatalog, p => p.RequireRole(Admin, Manager));
        o.AddPolicy(CanManageSettings, p => p.RequireRole(Admin));
    }

    public static async Task EnsureRolesAsync(RoleManager<IdentityRole> roles)
    {
        foreach (var role in All)
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));
    }

    /// <summary>
    /// `dotnet BeirutLights.Web.dll create-admin you@example.com 'password'`: creates (or resets) an account and
    /// grants Admin, so a prepared database can ship with a working admin login.
    /// </summary>
    public static async Task<int> RunCreateAdminCommandAsync(IServiceProvider services, string email, string password)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        await StoreDatabase.InitializeAsync(sp);
        await EnsureRolesAsync(sp.GetRequiredService<RoleManager<IdentityRole>>());
        var users = sp.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new AppUser
            {
                UserName = email,
                Email = email,
                FullName = "Admin",
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow,
                LastSignInAt = DateTime.UtcNow
            };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                Console.Error.WriteLine(string.Join("; ", created.Errors.Select(e => e.Description)));
                return 1;
            }
        }
        else
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var reset = await users.ResetPasswordAsync(user, token, password);
            if (!reset.Succeeded)
            {
                Console.Error.WriteLine(string.Join("; ", reset.Errors.Select(e => e.Description)));
                return 1;
            }
        }

        if (!await users.IsInRoleAsync(user, Admin))
            await users.AddToRoleAsync(user, Admin);
        await users.SetLockoutEndDateAsync(user, null);
        await users.UpdateSecurityStampAsync(user);
        Console.WriteLine($"{email} is now an admin. Sign in with the password you supplied.");
        return 0;
    }

    /// <summary>`dotnet BeirutLights.Web.dll make-admin you@example.com`: grants Admin to an account that already signed up.</summary>
    public static async Task<int> RunMakeAdminCommandAsync(IServiceProvider services, string email)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        await StoreDatabase.InitializeAsync(sp);
        await EnsureRolesAsync(sp.GetRequiredService<RoleManager<IdentityRole>>());
        var users = sp.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            Console.Error.WriteLine($"No account with email {email}. Sign up on the site first (you choose the password), then run this again.");
            return 1;
        }
        if (await users.IsInRoleAsync(user, Admin))
        {
            Console.WriteLine($"{email} is already an admin.");
            return 0;
        }
        var result = await users.AddToRoleAsync(user, Admin);
        if (!result.Succeeded)
        {
            Console.Error.WriteLine(string.Join("; ", result.Errors.Select(e => e.Description)));
            return 1;
        }
        // Role claims are read at sign-in: the user must sign out and in again to see /admin.
        await users.UpdateSecurityStampAsync(user);
        Console.WriteLine($"{email} is now an admin. Sign in again and open /admin/.");
        return 0;
    }
}
