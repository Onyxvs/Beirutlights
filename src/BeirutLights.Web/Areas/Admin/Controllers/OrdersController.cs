using BeirutLights.Web.Data;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Areas.Admin.Controllers;

public sealed record AdminOrderList(IReadOnlyList<Order> Orders, OrderStatus? Status, string? Query, int Page, int Pages, int Total, int PendingCount);

[Route("admin/orders")]
[Authorize(Policy = StaffRoles.CanManageOrders)]
public sealed class OrdersController(StoreDbContext db, OrderService orders, AuditLog audit) : AdminControllerBase
{
    private const int PageSize = 25;

    [HttpGet("")]
    public async Task<IActionResult> Index(OrderStatus? status, string? q, int page = 1, CancellationToken ct = default)
    {
        Title("الطلبات");
        var query = Filter(status, q);
        var total = await query.CountAsync(ct);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        var list = await query.Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .AsSplitQuery().ToListAsync(ct);
        var pending = await db.Orders.CountAsync(o => o.Status == OrderStatus.Pending, ct);
        return View(new AdminOrderList(list, status, q, page, pages, total, pending));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.History.OrderBy(h => h.CreatedAt))
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();
        Title($"الطلب {order.Number}");
        return View(order);
    }

    [HttpPost("{id:int}/status")]
    public async Task<IActionResult> ChangeStatus(int id, OrderStatus status, string? note, CancellationToken ct)
    {
        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, 500)];
        var problem = await orders.ChangeStatusAsync(id, status, cleanNote, ct);
        if (problem is null)
        {
            var number = await db.Orders.Where(o => o.Id == id).Select(o => o.Number).FirstAsync(ct);
            await audit.WriteAsync("order.status", "Order", number, $"→ {status}{(cleanNote is null ? "" : $" ({cleanNote})")}", ct);
            Flash($"تم تحديث حالة الطلب إلى «{NotificationService.StatusLabel(status)}» وإبلاغ العميل.");
        }
        else Flash(problem, ok: false);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:int}/note")]
    public async Task<IActionResult> SaveNote(int id, string? staffNote, CancellationToken ct)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();
        order.StaffNote = string.IsNullOrWhiteSpace(staffNote) ? null : staffNote.Trim()[..Math.Min(staffNote.Trim().Length, 2000)];
        order.UpdatedAt = DateTime.UtcNow;
        audit.Add("order.note", "Order", order.Number);
        await db.SaveChangesAsync(ct);
        Flash("تم حفظ الملاحظة الداخلية.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet("export.csv")]
    public async Task<IActionResult> Export(OrderStatus? status, string? q, CancellationToken ct)
    {
        var list = await Filter(status, q).Include(o => o.Items).OrderByDescending(o => o.CreatedAt).AsSplitQuery().ToListAsync(ct);
        await audit.WriteAsync("order.export", "Order", null, $"{list.Count} rows", ct);
        return Csv($"orders-{StoreTime.Now:yyyyMMdd-HHmm}.csv",
            ["رقم الطلب", "التاريخ", "الحالة", "العميل", "الهاتف", "البريد", "المحافظة", "المدينة", "الشارع", "المنتجات", "المجموع الفرعي", "الخصم", "التوصيل", "الإجمالي", "رمز الخصم"],
            list.Select(o => new object?[]
            {
                o.Number, o.CreatedAt.ToStore(), NotificationService.StatusLabel(o.Status), o.CustomerName,
                Jordan.FormatMobile(o.Phone), o.Email, o.Governorate, o.City, o.Street,
                string.Join(" | ", o.Items.Select(i => $"{i.ProductName} × {i.Quantity}")),
                o.Subtotal, o.Discount, o.ShippingFee, o.Total, o.CouponCode
            }));
    }

    private IQueryable<Order> Filter(OrderStatus? status, string? q)
    {
        var query = db.Orders.AsNoTracking();
        if (status is { } s) query = query.Where(o => o.Status == s);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var phone = Jordan.NormalizeMobile(term);
            query = query.Where(o => o.Number.Contains(term.ToUpper()) || o.CustomerName.Contains(term) || o.Email.Contains(term)
                                     || (phone != null && o.Phone == phone));
        }
        return query;
    }
}
