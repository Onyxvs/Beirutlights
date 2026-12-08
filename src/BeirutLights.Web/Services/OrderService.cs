using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using BeirutLights.Web.Data;
using BeirutLights.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

/// <summary>What the customer submitted at checkout (address already resolved and the phone normalised).</summary>
public sealed record CheckoutRequest(
    string CustomerName, string Email, string Phone,
    string Governorate, string City, string Street, string? Building, string? AddressDetails,
    string? Note, PaymentMethod PaymentMethod, decimal ExpectedTotal, bool SaveAddress);

public enum PlaceOrderProblem { None, EmptyCart, CartChanged, TotalChanged, OutOfStock, CouponInvalid, NotDeliverable, PaymentUnavailable }

public sealed record PlaceOrderResult(Order? Order, PlaceOrderProblem Problem, string? Message)
{
    public bool Succeeded => Order is not null;
}

/// <summary>
/// Turns the current cart into an order. The cart is re-validated and re-priced at the moment of ordering;
/// stock and coupon use are claimed with conditional updates in one transaction, so concurrent orders can
/// never oversell or overuse a coupon. Orders are placed one at a time (single SQLite writer).
/// </summary>
public sealed class OrderService(
    StoreDbContext db,
    CartService cart,
    IEmailSender email,
    NotificationService notifications,
    IOptionsSnapshot<CommerceOptions> commerceOptions,
    IOptionsSnapshot<BrandOptions> brandOptions,
    ILogger<OrderService> logger)
{
    private static readonly SemaphoreSlim PlacementGate = new(1, 1);
    private readonly CommerceOptions _commerce = commerceOptions.Value;

    public static string FormatNumber(int id) => $"BL-{100000 + id}";

    public async Task<PlaceOrderResult> PlaceOrderAsync(CheckoutRequest request, string? userId, CancellationToken ct = default)
    {
        if (!_commerce.Checkout.EffectiveGovernorates.Contains(request.Governorate))
            return Fail(PlaceOrderProblem.NotDeliverable, "لا نوصل إلى هذه المحافظة حاليًا.");
        if (request.PaymentMethod != PaymentMethod.CashOnDelivery || !_commerce.Checkout.CashOnDelivery)
            return Fail(PlaceOrderProblem.PaymentUnavailable, "طريقة الدفع غير متاحة.");

        Order order;
        await PlacementGate.WaitAsync(ct);
        try
        {
            var summary = await cart.GetSummaryAsync(request.Governorate, ct);
            if (summary.IsEmpty) return Fail(PlaceOrderProblem.EmptyCart, "سلتك فارغة.");
            if (summary.Notices.Count > 0) return Fail(PlaceOrderProblem.CartChanged, string.Join(" ", summary.Notices));
            if (!summary.CanCheckout) return Fail(PlaceOrderProblem.OutOfStock, "احذف المنتجات غير المتوفرة من السلة لإتمام الطلب.");
            if (summary.Coupon is { IsValid: false } badCoupon) return Fail(PlaceOrderProblem.CouponInvalid, badCoupon.Problem);
            if (summary.Shipping is null) return Fail(PlaceOrderProblem.NotDeliverable, "اختر محافظة التوصيل.");
            if (summary.Total.Amount != request.ExpectedTotal)
                return Fail(PlaceOrderProblem.TotalChanged, $"تغيّر إجمالي الطلب إلى {summary.Total.Display}. راجع الملخص ثم أكّد الطلب.");

            var productIds = summary.Lines.Select(l => l.ProductId).ToList();
            var skus = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Sku, ct);

            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // Claim stock: only succeeds while enough remains (untracked stock = null always succeeds).
            foreach (var line in summary.Lines)
            {
                var q = line.Quantity;
                var claimed = await db.Products
                    .Where(p => p.Id == line.ProductId && p.IsPublished && (p.StockQuantity == null || p.StockQuantity >= q))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.StockQuantity, p => p.StockQuantity == null ? null : p.StockQuantity - q)
                        .SetProperty(p => p.TotalSales, p => p.TotalSales + q), ct);
                if (claimed == 0)
                {
                    await tx.RollbackAsync(ct);
                    return Fail(PlaceOrderProblem.OutOfStock, $"نفدت الكمية المطلوبة من «{line.Name}». حدّث السلة وحاول مرة أخرى.");
                }
            }

            if (summary.Coupon is { } coupon)
            {
                var used = await db.Coupons
                    .Where(c => c.Code == coupon.Code && c.IsActive && (c.UsageLimit == null || c.UsedCount < c.UsageLimit))
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedCount, c => c.UsedCount + 1), ct);
                if (used == 0)
                {
                    await tx.RollbackAsync(ct);
                    return Fail(PlaceOrderProblem.CouponInvalid, "لم يعد رمز الخصم صالحًا. أزله من السلة وحاول مرة أخرى.");
                }
            }

            order = new Order
            {
                // Unique placeholder until the ID-based number is assigned below (same transaction).
                Number = "TMP-" + Guid.NewGuid().ToString("N")[..12],
                UserId = userId,
                CustomerName = request.CustomerName,
                Email = request.Email,
                Phone = request.Phone,
                Governorate = request.Governorate,
                City = request.City,
                Street = request.Street,
                Building = request.Building,
                AddressDetails = request.AddressDetails,
                CustomerNote = request.Note,
                PaymentMethod = request.PaymentMethod,
                Currency = _commerce.Currency,
                Subtotal = summary.Subtotal.Amount,
                Discount = summary.Discount.Amount,
                ShippingFee = summary.Shipping.Amount,
                Total = summary.Total.Amount,
                CouponCode = summary.Coupon?.Code,
                Items = summary.Lines.Select(l => new OrderItem
                {
                    ProductId = l.ProductId,
                    ProductName = l.Name,
                    Sku = skus.GetValueOrDefault(l.ProductId),
                    ImageUrl = l.ImageUrl,
                    UnitPrice = l.UnitPrice.Amount,
                    Quantity = l.Quantity,
                    LineTotal = l.LineTotal.Amount
                }).ToList(),
                History = [new OrderStatusEvent { Status = OrderStatus.Pending, Note = "تم استلام الطلب" }]
            };
            db.Orders.Add(order);
            await db.SaveChangesAsync(ct);
            order.Number = FormatNumber(order.Id);
            notifications.AddOrderStatus(order);

            if (request.SaveAddress && userId is not null)
                await SaveAddressAsync(userId, request, ct);

            await cart.ClearAsync(ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            PlacementGate.Release();
        }

        logger.LogInformation("Order {Number} placed: {Total} {Currency}, {Items} items", order.Number, order.Total, order.Currency, order.Items.Count);
        await SendEmailsAsync(order, ct);
        return new PlaceOrderResult(order, PlaceOrderProblem.None, null);
    }

    /// <summary>Statuses an order can move to from its current one (cancelled and delivered are final).</summary>
    public static IReadOnlyList<OrderStatus> AllowedNext(OrderStatus current) => current switch
    {
        OrderStatus.Pending => [OrderStatus.Confirmed, OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Cancelled],
        OrderStatus.Confirmed => [OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Cancelled],
        OrderStatus.Processing => [OrderStatus.Shipped, OrderStatus.Cancelled],
        OrderStatus.Shipped => [OrderStatus.Delivered, OrderStatus.Cancelled],
        _ => []
    };

    /// <summary>
    /// Moves an order to a new status, records it in the history and notifies the customer. Cancelling puts the
    /// items back in stock and gives the coupon use back. Returns null on success, or why it isn't allowed.
    /// </summary>
    public async Task<string?> ChangeStatusAsync(int orderId, OrderStatus next, string? note, CancellationToken ct = default)
    {
        Order? order;
        await PlacementGate.WaitAsync(ct);
        try
        {
            order = await db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == orderId, ct);
            if (order is null) return "الطلب غير موجود.";
            if (!AllowedNext(order.Status).Contains(next))
                return $"لا يمكن تغيير حالة الطلب من «{NotificationService.StatusLabel(order.Status)}» إلى «{NotificationService.StatusLabel(next)}».";

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (next == OrderStatus.Cancelled)
            {
                foreach (var item in order.Items)
                {
                    var q = item.Quantity;
                    await db.Products.Where(p => p.Id == item.ProductId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(p => p.StockQuantity, p => p.StockQuantity == null ? null : p.StockQuantity + q)
                            .SetProperty(p => p.TotalSales, p => p.TotalSales >= q ? p.TotalSales - q : 0), ct);
                }
                if (order.CouponCode is { } code)
                    await db.Coupons.Where(c => c.Code == code && c.UsedCount > 0)
                        .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedCount, c => c.UsedCount - 1), ct);
            }

            order.Status = next;
            order.UpdatedAt = DateTime.UtcNow;
            db.OrderStatusEvents.Add(new OrderStatusEvent { OrderId = order.Id, Status = next, Note = note });
            notifications.AddOrderStatus(order);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            PlacementGate.Release();
        }

        logger.LogInformation("Order {Number} → {Status}", order.Number, next);
        await notifications.SendStatusEmailAsync(order, ct);
        return null;
    }

    /// <summary>A customer may cancel their own order while it is still awaiting confirmation.</summary>
    public async Task<string?> CancelByCustomerAsync(string number, string userId, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Number == number && o.UserId == userId, ct);
        if (order is null) return "الطلب غير موجود.";
        if (order.Status != OrderStatus.Pending) return "لا يمكن إلغاء الطلب بعد تأكيده. تواصل معنا للمساعدة.";
        return await ChangeStatusAsync(order.Id, OrderStatus.Cancelled, "ألغاه العميل", ct);
    }

    public Task<List<Order>> ListForUserAsync(string userId, CancellationToken ct = default) =>
        db.Orders.AsNoTracking()
            .Where(o => o.UserId == userId)
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .ToListAsync(ct);

    /// <summary>The order if the visitor may see it: the signed-in owner, or anyone holding the order's access key.</summary>
    public Task<Order?> FindForViewerAsync(string number, Guid? key, string? userId, CancellationToken ct = default) =>
        db.Orders.AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.History.OrderBy(h => h.CreatedAt))
            .FirstOrDefaultAsync(o => o.Number == number && ((userId != null && o.UserId == userId) || (key != null && o.AccessKey == key)), ct);

    private async Task SaveAddressAsync(string userId, CheckoutRequest r, CancellationToken ct)
    {
        var addresses = await db.Addresses.Where(a => a.UserId == userId).ToListAsync(ct);
        if (addresses.Count >= Controllers.AccountController.MaxAddresses) return;
        if (addresses.Any(a => a.Governorate == r.Governorate && a.City == r.City && a.Street == r.Street && a.Building == r.Building)) return;
        db.Addresses.Add(new CustomerAddress
        {
            UserId = userId,
            Label = addresses.Count == 0 ? "المنزل" : $"عنوان {addresses.Count + 1}",
            RecipientName = r.CustomerName,
            Phone = r.Phone,
            Governorate = r.Governorate,
            City = r.City,
            Street = r.Street,
            Building = r.Building,
            Details = r.AddressDetails,
            IsDefault = addresses.Count == 0
        });
    }

    // ------------------------------------------------------------------ emails

    private async Task SendEmailsAsync(Order order, CancellationToken ct)
    {
        if (!email.CanSend) return;
        var brand = brandOptions.Value;
        try
        {
            await email.SendAsync(order.Email, $"تم استلام طلبك {order.Number} – {brand.NameAr}", OrderEmail(order, forStore: false), ct);
            var notify = _commerce.Checkout.NotifyEmail ?? brand.Email;
            if (!string.IsNullOrWhiteSpace(notify))
                await email.SendAsync(notify, $"طلب جديد {order.Number} – {order.Total.ToString("0.00", CultureInfo.InvariantCulture)} د.ا", OrderEmail(order, forStore: true), ct);
        }
        catch (Exception ex)
        {
            // The order is placed; a mail failure must not undo it.
            logger.LogError(ex, "Order {Number}: confirmation email failed", order.Number);
        }
    }

    private string OrderEmail(Order o, bool forStore)
    {
        static string E(string? s) => EmailHtml.Encoder.Encode(s ?? "");
        string M(decimal v) => E($"{_commerce.PricePrefix}{v.ToString("0.00", CultureInfo.InvariantCulture)}{_commerce.PriceSuffix}");
        var site = brandOptions.Value.SiteUrl.TrimEnd('/');
        var link = $"{site}/orders/{o.Number}/?key={o.AccessKey:N}";

        var sb = new StringBuilder();
        sb.Append("""<div dir="rtl" style="font-family:Tahoma,Arial,sans-serif;font-size:15px;line-height:1.8;color:#192a3d">""");
        sb.Append(forStore
            ? $"<p>طلب جديد <b>{E(o.Number)}</b> من {E(o.CustomerName)} — <span dir=\"ltr\">{E(Jordan.FormatMobile(o.Phone))}</span>، {E(o.Email)}.</p>"
            : $"<p>مرحبًا {E(o.CustomerName)}،</p><p>شكرًا لطلبك من أضواء بيروت. استلمنا طلبك رقم <b>{E(o.Number)}</b> وسنتواصل معك لتأكيد موعد التوصيل.</p>");
        sb.Append("""<table cellpadding="6" style="border-collapse:collapse;width:100%;max-width:560px">""");
        foreach (var i in o.Items)
            sb.Append($"<tr style=\"border-bottom:1px solid #e3e9ef\"><td>{E(i.ProductName)} × {i.Quantity}</td><td style=\"text-align:left\">{M(i.LineTotal)}</td></tr>");
        sb.Append($"<tr><td>المجموع الفرعي</td><td style=\"text-align:left\">{M(o.Subtotal)}</td></tr>");
        if (o.Discount > 0) sb.Append($"<tr><td>الخصم ({E(o.CouponCode)})</td><td style=\"text-align:left\">− {M(o.Discount)}</td></tr>");
        sb.Append($"<tr><td>التوصيل</td><td style=\"text-align:left\">{(o.ShippingFee == 0 ? "مجاني" : M(o.ShippingFee))}</td></tr>");
        sb.Append($"<tr><td><b>الإجمالي (الدفع عند الاستلام)</b></td><td style=\"text-align:left\"><b>{M(o.Total)}</b></td></tr></table>");
        sb.Append($"<p><b>التوصيل إلى:</b> {E(o.Governorate)}، {E(o.City)}، {E(o.Street)}{(o.Building is null ? "" : "، " + E(o.Building))}{(o.AddressDetails is null ? "" : " — " + E(o.AddressDetails))}</p>");
        if (!string.IsNullOrWhiteSpace(o.CustomerNote)) sb.Append($"<p><b>ملاحظات:</b> {E(o.CustomerNote)}</p>");
        if (!forStore) sb.Append($"<p><a href=\"{E(link)}\">عرض الطلب ومتابعة حالته</a></p>");
        sb.Append("</div>");
        return sb.ToString();
    }

    private static PlaceOrderResult Fail(PlaceOrderProblem problem, string? message) => new(null, problem, message);
}
