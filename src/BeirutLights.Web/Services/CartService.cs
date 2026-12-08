using System.Security.Claims;
using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

public enum CartAddStatus { Added, LimitedToStock, NotFound, Unavailable }

public sealed record CartAddResult(CartAddStatus Status, string Message, int Quantity = 0);

public sealed record CartLine(
    int ProductId, string Name, string Slug, string? ImageUrl,
    Money UnitPrice, Money? RegularPrice, int Quantity, int MaxQuantity, Money LineTotal, bool Available);

public sealed record AppliedCoupon(string Code, string? Description, bool IsValid, string? Problem, bool FreeShipping);

public sealed record CartSummary(
    IReadOnlyList<CartLine> Lines,
    int ItemCount,
    Money Subtotal,
    Money Discount,
    AppliedCoupon? Coupon,
    string? Governorate,
    Money? Shipping,
    bool ShippingIsEstimate,
    Money? FreeShippingRemaining,
    Money Total,
    IReadOnlyList<string> Notices)
{
    public bool IsEmpty => Lines.Count == 0;
    public bool CanCheckout => ItemCount > 0 && Lines.All(l => l.Available);
}

/// <summary>The outcome of applying a coupon to a subtotal (shared with checkout).</summary>
public sealed record CouponEvaluation(decimal Discount, bool FreeShipping, string? Problem)
{
    public bool IsValid => Problem is null;
}

/// <summary>
/// The shopping cart. Anonymous carts are identified by the HttpOnly bl.cart cookie (a random GUID); a signed-in
/// customer has one cart tied to the account, and an anonymous cart is merged into it on sign-in.
/// </summary>
public sealed class CartService(StoreDbContext db, IHttpContextAccessor httpAccessor, IOptionsSnapshot<CommerceOptions> commerceOptions)
{
    public const string CookieName = "bl.cart";
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(30);

    private readonly CommerceOptions _commerce = commerceOptions.Value;
    private HttpContext Http => httpAccessor.HttpContext ?? throw new InvalidOperationException("No HTTP request.");
    private string? UserId => Http.User.Identity?.IsAuthenticated == true ? Http.User.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    // ------------------------------------------------------------------ cart lookup

    private async Task<Cart?> FindCartAsync(CancellationToken ct)
    {
        var userId = UserId;
        if (userId is not null)
            return await db.Carts.Include(c => c.Items).OrderByDescending(c => c.UpdatedAt).FirstOrDefaultAsync(c => c.UserId == userId, ct);
        return CookieCartId() is { } id
            ? await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id && c.UserId == null, ct)
            : null;
    }

    private async Task<Cart> GetOrCreateCartAsync(CancellationToken ct)
    {
        var cart = await FindCartAsync(ct);
        if (cart is not null) return cart;

        cart = new Cart { UserId = UserId };
        db.Carts.Add(cart);
        if (cart.UserId is null) WriteCookie(cart.Id);
        return cart;
    }

    private Guid? CookieCartId() =>
        Http.Request.Cookies.TryGetValue(CookieName, out var raw) && Guid.TryParse(raw, out var id) ? id : null;

    private void WriteCookie(Guid id) =>
        Http.Response.Cookies.Append(CookieName, id.ToString("N"), new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Http.Request.IsHttps,
            IsEssential = true,
            Expires = DateTimeOffset.UtcNow.Add(CookieLifetime)
        });

    // ------------------------------------------------------------------ changes

    public async Task<CartAddResult> AddAsync(int productId, int quantity, CancellationToken ct = default)
    {
        quantity = Math.Max(1, quantity);
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId && p.IsPublished, ct);
        if (product is null) return new(CartAddStatus.NotFound, "هذا المنتج غير موجود.");
        if (!IsSellable(product)) return new(CartAddStatus.Unavailable, $"«{product.Name}» غير متوفر حاليًا.");

        var cart = await GetOrCreateCartAsync(ct);
        var item = cart.Items.FirstOrDefault(i => i.ProductId == productId);
        var max = MaxQuantity(product);
        var wanted = (item?.Quantity ?? 0) + quantity;
        var final = Math.Min(wanted, max);

        if (item is null) cart.Items.Add(new CartItem { ProductId = productId, Quantity = final });
        else item.Quantity = final;
        cart.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return final < wanted
            ? new(CartAddStatus.LimitedToStock, $"أضفنا الحد الأقصى المتاح من «{product.Name}» ({final}).", final)
            : new(CartAddStatus.Added, $"أُضيف «{product.Name}» إلى السلة.", final);
    }

    /// <summary>Sets a line's quantity; 0 or less removes it. Returns the quantity actually kept.</summary>
    public async Task<int> UpdateQuantityAsync(int productId, int quantity, CancellationToken ct = default)
    {
        var cart = await FindCartAsync(ct);
        var item = cart?.Items.FirstOrDefault(i => i.ProductId == productId);
        if (cart is null || item is null) return 0;

        if (quantity <= 0)
        {
            cart.Items.Remove(item);
            db.CartItems.Remove(item);
        }
        else
        {
            var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId, ct);
            item.Quantity = Math.Min(quantity, product is null ? quantity : MaxQuantity(product));
        }
        cart.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return quantity <= 0 ? 0 : item.Quantity;
    }

    public Task RemoveAsync(int productId, CancellationToken ct = default) => UpdateQuantityAsync(productId, 0, ct);

    /// <summary>Applies a coupon code. Returns null on success, or the reason it can't be used.</summary>
    public async Task<string?> ApplyCouponAsync(string? code, CancellationToken ct = default)
    {
        var normalized = NormalizeCode(code);
        if (normalized.Length == 0) return "أدخل رمز الخصم.";

        var cart = await FindCartAsync(ct);
        if (cart is null || cart.Items.Count == 0) return "أضف منتجات إلى السلة أولًا.";

        var coupon = await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == normalized, ct);
        var summary = await GetSummaryAsync(null, ct);
        var evaluation = EvaluateCoupon(coupon, summary.Subtotal.Amount, DateTime.UtcNow);
        if (!evaluation.IsValid) return evaluation.Problem;

        cart.CouponCode = normalized;
        cart.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task RemoveCouponAsync(CancellationToken ct = default)
    {
        var cart = await FindCartAsync(ct);
        if (cart is null) return;
        cart.CouponCode = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Empties the cart and drops its coupon (after an order is placed). Saved by the caller.</summary>
    public async Task ClearAsync(CancellationToken ct = default)
    {
        var cart = await FindCartAsync(ct);
        if (cart is null) return;
        db.CartItems.RemoveRange(cart.Items);
        cart.Items.Clear();
        cart.CouponCode = null;
        cart.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>On sign-in: moves the anonymous (cookie) cart into the customer's cart and forgets the cookie.</summary>
    public async Task MergeAnonymousCartAsync(string userId, CancellationToken ct = default)
    {
        if (CookieCartId() is not { } anonId) return;
        var anon = await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == anonId && c.UserId == null, ct);
        Http.Response.Cookies.Delete(CookieName);
        if (anon is null) return;

        if (anon.Items.Count > 0)
        {
            var mine = await db.Carts.Include(c => c.Items).OrderByDescending(c => c.UpdatedAt).FirstOrDefaultAsync(c => c.UserId == userId, ct);
            if (mine is null)
            {
                // Adopt the anonymous cart as the account's cart.
                anon.UserId = userId;
                anon.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                return;
            }
            foreach (var item in anon.Items)
            {
                var existing = mine.Items.FirstOrDefault(i => i.ProductId == item.ProductId);
                if (existing is null) mine.Items.Add(new CartItem { ProductId = item.ProductId, Quantity = Math.Min(item.Quantity, _commerce.MaxQuantityPerLine) });
                else existing.Quantity = Math.Min(existing.Quantity + item.Quantity, _commerce.MaxQuantityPerLine);
            }
            mine.CouponCode ??= anon.CouponCode;
            mine.UpdatedAt = DateTime.UtcNow;
        }
        db.Carts.Remove(anon);
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ reading

    /// <summary>Number of items (sum of quantities) for the header badge; never creates a cart.</summary>
    public async Task<int> GetItemCountAsync(CancellationToken ct = default)
    {
        var userId = UserId;
        IQueryable<Cart> carts;
        if (userId is not null) carts = db.Carts.Where(c => c.UserId == userId);
        else if (CookieCartId() is { } id) carts = db.Carts.Where(c => c.Id == id && c.UserId == null);
        else return 0;
        return await carts.SelectMany(c => c.Items).SumAsync(i => (int?)i.Quantity, ct) ?? 0;
    }

    /// <summary>
    /// The priced cart. Lines are re-checked against the catalog every time: unpublished products are removed,
    /// quantities above stock are lowered (with a notice), out-of-stock lines are kept but not charged.
    /// </summary>
    public async Task<CartSummary> GetSummaryAsync(string? governorate, CancellationToken ct = default)
    {
        var notices = new List<string>();
        var cart = await FindCartAsync(ct);
        var lines = new List<CartLine>();
        decimal subtotal = 0;

        if (cart is not null && cart.Items.Count > 0)
        {
            var ids = cart.Items.Select(i => i.ProductId).ToList();
            var products = await db.Products.AsNoTracking().Include(p => p.Images)
                .Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
            var changed = false;

            foreach (var item in cart.Items.OrderBy(i => i.AddedAt).ThenBy(i => i.Id).ToList())
            {
                if (!products.TryGetValue(item.ProductId, out var p) || !p.IsPublished)
                {
                    notices.Add($"تمت إزالة منتج لم يعد متاحًا من سلتك{(p is null ? "" : $" («{p.Name}»)")}.");
                    cart.Items.Remove(item);
                    db.CartItems.Remove(item);
                    changed = true;
                    continue;
                }

                var available = IsSellable(p);
                var max = MaxQuantity(p);
                if (available && item.Quantity > max)
                {
                    notices.Add($"الكمية المتاحة من «{p.Name}» هي {max}، فعدّلنا الكمية في سلتك.");
                    item.Quantity = max;
                    changed = true;
                }
                if (!available) notices.Add($"«{p.Name}» غير متوفر حاليًا. احذفه من السلة لإتمام الطلب.");

                var lineTotal = available ? p.EffectivePrice * item.Quantity : 0m;
                subtotal += lineTotal;
                lines.Add(new CartLine(
                    p.Id, p.Name, p.Slug,
                    p.Images.OrderBy(i => i.SortOrder).FirstOrDefault()?.ThumbnailUrl,
                    Money(p.EffectivePrice), p.OnSale ? Money(p.RegularPrice) : null,
                    item.Quantity, Math.Max(max, 1), Money(lineTotal), available));
            }
            if (changed)
            {
                cart.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }

        // Coupon
        AppliedCoupon? applied = null;
        var discount = 0m;
        var freeShippingByCoupon = false;
        if (cart?.CouponCode is { } code)
        {
            var coupon = await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code, ct);
            var evaluation = EvaluateCoupon(coupon, subtotal, DateTime.UtcNow);
            discount = evaluation.Discount;
            freeShippingByCoupon = evaluation.FreeShipping;
            applied = new AppliedCoupon(code, coupon?.Description, evaluation.IsValid, evaluation.Problem, evaluation.FreeShipping);
        }

        // Delivery
        var shipping = _commerce.Shipping;
        var afterDiscount = subtotal - discount;
        var validGovernorate = governorate is not null && Jordan.Governorates.Contains(governorate) ? governorate : null;
        var freeByThreshold = shipping.FreeShippingThreshold is { } threshold && afterDiscount >= threshold;
        decimal? shippingFee = validGovernorate is null || lines.Count == 0
            ? null
            : freeShippingByCoupon || freeByThreshold ? 0m : shipping.FeeFor(validGovernorate);
        Money? remaining = shipping.FreeShippingThreshold is { } t && afterDiscount > 0 && afterDiscount < t && !freeShippingByCoupon
            ? Money(t - afterDiscount)
            : null;

        return new CartSummary(
            lines,
            lines.Where(l => l.Available).Sum(l => l.Quantity),
            Money(subtotal),
            Money(discount),
            applied,
            validGovernorate,
            shippingFee is { } fee ? Money(fee) : null,
            shipping.IsEstimate,
            remaining,
            Money(afterDiscount + (shippingFee ?? 0m)),
            notices);
    }

    // ------------------------------------------------------------------ rules

    public static string NormalizeCode(string? code) => (code ?? "").Trim().ToUpperInvariant();

    public static CouponEvaluation EvaluateCoupon(Coupon? coupon, decimal subtotal, DateTime nowUtc)
    {
        if (coupon is null || !coupon.IsActive) return new(0, false, "رمز الخصم غير صالح.");
        if (coupon.StartsAt is { } start && nowUtc < start) return new(0, false, "رمز الخصم غير فعّال بعد.");
        if (coupon.ExpiresAt is { } end && nowUtc >= end) return new(0, false, "انتهت صلاحية رمز الخصم.");
        if (coupon.UsageLimit is { } limit && coupon.UsedCount >= limit) return new(0, false, "تم استخدام رمز الخصم بالحد الأقصى.");
        if (coupon.MinimumSubtotal is { } min && subtotal < min)
            return new(0, false, $"يتطلب رمز الخصم مشتريات بقيمة {min:0.00} د.ا على الأقل.");

        var discount = coupon.Type switch
        {
            CouponType.Percent => Math.Round(subtotal * Math.Clamp(coupon.Amount, 0, 100) / 100m, 2, MidpointRounding.AwayFromZero),
            CouponType.FixedAmount => Math.Min(Math.Max(coupon.Amount, 0), subtotal),
            _ => 0m
        };
        return new(discount, coupon.Type == CouponType.FreeShipping, null);
    }

    private static bool IsSellable(ProductEntity p) =>
        p.IsPublished && p.IsPurchasable && p.StockStatus != StockStatus.OutOfStock && p.StockQuantity is not <= 0;

    private int MaxQuantity(ProductEntity p) =>
        Math.Min(_commerce.MaxQuantityPerLine, p.StockQuantity is { } stock && p.StockStatus != StockStatus.OnBackorder ? stock : int.MaxValue);

    private Money Money(decimal amount) => new(amount, _commerce.PricePrefix, _commerce.PriceSuffix, _commerce.Currency);
}
