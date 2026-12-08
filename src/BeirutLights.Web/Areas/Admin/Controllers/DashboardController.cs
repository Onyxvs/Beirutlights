using BeirutLights.Web.Services;
using BeirutLights.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Areas.Admin.Controllers;

public sealed record DailySales(DateOnly Day, decimal Revenue, int Orders);

public sealed record TopProduct(int ProductId, string Name, int Quantity, decimal Revenue);

public sealed record LowStockProduct(int Id, string Name, int? Quantity, StockStatus Status);

public sealed record DashboardModel(
    decimal RevenueToday, int OrdersToday,
    decimal Revenue30, int Orders30, decimal AverageOrder30,
    int PendingOrders, int CustomersTotal, int NewCustomers30,
    IReadOnlyList<DailySales> Last14Days,
    IReadOnlyList<TopProduct> TopProducts,
    IReadOnlyList<LowStockProduct> LowStock,
    IReadOnlyList<Order> RecentOrders);

[Route("admin")]
public sealed class DashboardController(StoreDbContext db) : AdminControllerBase
{
    public const int LowStockThreshold = 5;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Title("نظرة عامة");
        var now = DateTime.UtcNow;
        var since30 = now.AddDays(-30);
        var todayStart = StoreTime.FromStore(StoreTime.Now.Date);

        // Sales = every order that isn't cancelled. Amounts are summed in memory (SQLite has no decimal SUM).
        var recent = await db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= since30 && o.Status != OrderStatus.Cancelled)
            .Select(o => new { o.Id, o.CreatedAt, o.Total })
            .ToListAsync(ct);
        var today = recent.Where(o => o.CreatedAt >= todayStart).ToList();

        var last14 = Enumerable.Range(0, 14)
            .Select(i => DateOnly.FromDateTime(StoreTime.Now.Date.AddDays(-13 + i)))
            .Select(day => new DailySales(day,
                recent.Where(o => DateOnly.FromDateTime(o.CreatedAt.ToStore()) == day).Sum(o => o.Total),
                recent.Count(o => DateOnly.FromDateTime(o.CreatedAt.ToStore()) == day)))
            .ToList();

        var recentIds = recent.Select(o => o.Id).ToList();
        var items = await db.OrderItems.AsNoTracking()
            .Where(i => recentIds.Contains(i.OrderId))
            .Select(i => new { i.ProductId, i.ProductName, i.Quantity, i.LineTotal })
            .ToListAsync(ct);
        var top = items.GroupBy(i => i.ProductId)
            .Select(g => new TopProduct(g.Key, g.Last().ProductName, g.Sum(i => i.Quantity), g.Sum(i => i.LineTotal)))
            .OrderByDescending(t => t.Quantity).Take(5).ToList();

        var lowStock = await db.Products.AsNoTracking()
            .Where(p => p.IsPublished && (p.StockStatus == StockStatus.OutOfStock || (p.StockQuantity != null && p.StockQuantity <= LowStockThreshold)))
            .OrderBy(p => p.StockQuantity)
            .Select(p => new LowStockProduct(p.Id, p.Name, p.StockQuantity, p.StockStatus))
            .Take(8).ToListAsync(ct);

        var latest = await db.Orders.AsNoTracking().OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id).Take(8).ToListAsync(ct);

        var revenue30 = recent.Sum(o => o.Total);
        return View(new DashboardModel(
            today.Sum(o => o.Total), today.Count,
            revenue30, recent.Count, recent.Count == 0 ? 0 : Math.Round(revenue30 / recent.Count, 2),
            await db.Orders.CountAsync(o => o.Status == OrderStatus.Pending, ct),
            await db.Users.CountAsync(ct),
            await db.Users.CountAsync(u => u.CreatedAt >= since30, ct),
            last14, top, lowStock, latest));
    }
}
