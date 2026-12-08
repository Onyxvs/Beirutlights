using System.Security.Claims;
using BeirutLights.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Services;

/// <summary>The signed-in customer's wishlist (favourites). Loaded once per request for the heart buttons.</summary>
public sealed class WishlistService(StoreDbContext db, IHttpContextAccessor http)
{
    public const int MaxItems = 100;
    private HashSet<int>? _ids;

    private string? UserId => http.HttpContext?.User.Identity?.IsAuthenticated == true
        ? http.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
        : null;

    public bool SignedIn => UserId is not null;

    /// <summary>Whether the product is in the current customer's wishlist (false for guests).</summary>
    public async Task<bool> ContainsAsync(int productId)
    {
        if (UserId is not { } userId) return false;
        _ids ??= (await db.WishlistItems.Where(w => w.UserId == userId).Select(w => w.ProductId).ToListAsync()).ToHashSet();
        return _ids.Contains(productId);
    }

    /// <summary>Adds or removes the product. Returns true if it is now in the wishlist.</summary>
    public async Task<bool> ToggleAsync(string userId, int productId, CancellationToken ct = default)
    {
        var existing = await db.WishlistItems.FirstOrDefaultAsync(w => w.UserId == userId && w.ProductId == productId, ct);
        if (existing is not null)
        {
            db.WishlistItems.Remove(existing);
            await db.SaveChangesAsync(ct);
            return false;
        }
        if (!await db.Products.AnyAsync(p => p.Id == productId && p.IsPublished, ct)) return false;
        if (await db.WishlistItems.CountAsync(w => w.UserId == userId, ct) >= MaxItems) return false;

        db.WishlistItems.Add(new WishlistItem { UserId = userId, ProductId = productId });
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Product IDs in the wishlist, newest first (only products still on sale are listed).</summary>
    public Task<List<int>> ProductIdsAsync(string userId, CancellationToken ct = default) =>
        db.WishlistItems.Where(w => w.UserId == userId && w.Product.IsPublished)
            .OrderByDescending(w => w.AddedAt).ThenByDescending(w => w.Id)
            .Select(w => w.ProductId)
            .ToListAsync(ct);
}
