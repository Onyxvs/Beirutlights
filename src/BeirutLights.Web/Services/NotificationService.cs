using BeirutLights.Web.Data;
using BeirutLights.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

/// <summary>
/// Customer notifications: an in-account inbox for signed-in customers, plus an email for every order status
/// change once email is configured (guests get the email only).
/// </summary>
public sealed class NotificationService(
    StoreDbContext db,
    IEmailSender email,
    IOptionsSnapshot<BrandOptions> brand,
    ILogger<NotificationService> logger)
{
    public static string StatusLabel(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "تم استلام الطلب",
        OrderStatus.Confirmed => "تم تأكيد الطلب",
        OrderStatus.Processing => "الطلب قيد التجهيز",
        OrderStatus.Shipped => "الطلب في الطريق إليك",
        OrderStatus.Delivered => "تم توصيل الطلب",
        OrderStatus.Cancelled => "تم إلغاء الطلب",
        _ => status.ToString()
    };

    /// <summary>Adds an inbox message (saved by the caller's SaveChanges).</summary>
    public void Add(string userId, string title, string? body, string? url) =>
        db.Notifications.Add(new Notification { UserId = userId, Title = title, Body = body, Url = url });

    /// <summary>
    /// Tells the customer about the order's current status: inbox message (if the order belongs to an account) now,
    /// email after the caller has saved. Call <see cref="SendStatusEmailAsync"/> after committing.
    /// </summary>
    public void AddOrderStatus(Order order)
    {
        if (order.UserId is null) return;
        Add(order.UserId, $"{StatusLabel(order.Status)} · {order.Number}", StatusMessage(order.Status), $"/orders/{order.Number}/");
    }

    public async Task SendStatusEmailAsync(Order order, CancellationToken ct = default)
    {
        if (!email.CanSend || order.Status == OrderStatus.Pending) return; // the confirmation email covers "received"
        var e = EmailHtml.Encoder;
        var link = $"{brand.Value.SiteUrl.TrimEnd('/')}/orders/{order.Number}/?key={order.AccessKey:N}";
        try
        {
            await email.SendAsync(order.Email, $"{StatusLabel(order.Status)} – {order.Number}",
                $"""
                <div dir="rtl" style="font-family:Tahoma,Arial,sans-serif;font-size:15px;line-height:1.8;color:#192a3d">
                <p>مرحبًا {e.Encode(order.CustomerName)}،</p>
                <p>{e.Encode(StatusMessage(order.Status))} (الطلب <b>{e.Encode(order.Number)}</b>)</p>
                <p><a href="{e.Encode(link)}">عرض الطلب</a></p>
                </div>
                """, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Order {Number}: status email failed", order.Number);
        }
    }

    public Task<int> UnreadCountAsync(string userId, CancellationToken ct = default) =>
        db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);

    /// <summary>The newest messages; opening the inbox marks them read.</summary>
    public async Task<List<Notification>> ListAndMarkReadAsync(string userId, int take, CancellationToken ct = default)
    {
        var list = await db.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(take)
            .ToListAsync(ct);
        await db.Notifications.Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTime.UtcNow), ct);
        return list;
    }

    private static string StatusMessage(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "استلمنا طلبك وسنتواصل معك لتأكيد موعد التوصيل.",
        OrderStatus.Confirmed => "أكدنا طلبك وسنبدأ بتجهيزه.",
        OrderStatus.Processing => "نجهّز طلبك الآن.",
        OrderStatus.Shipped => "طلبك في الطريق إليك. الدفع عند الاستلام.",
        OrderStatus.Delivered => "تم توصيل طلبك. شكرًا لتسوقك من أضواء بيروت!",
        OrderStatus.Cancelled => "تم إلغاء طلبك. إن كان لديك أي استفسار تواصل معنا.",
        _ => ""
    };
}
