using BeirutLights.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Services;

/// <summary>Deletes abandoned anonymous carts (30 days untouched) twice a day. Customers' own carts are kept.</summary>
public sealed class CartCleanupService(IServiceScopeFactory scopes, ILogger<CartCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(12);
    public static readonly TimeSpan AnonymousCartLifetime = TimeSpan.FromDays(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let the app finish starting (migrations, seeding) before the first run.
        try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); } catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var removed = await DeleteStaleAsync(scope.ServiceProvider.GetRequiredService<StoreDbContext>(), DateTime.UtcNow, stoppingToken);
                if (removed > 0) logger.LogInformation("Removed {Count} abandoned anonymous carts", removed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Cart cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static Task<int> DeleteStaleAsync(StoreDbContext db, DateTime nowUtc, CancellationToken ct = default)
    {
        var cutoff = nowUtc - AnonymousCartLifetime;
        return db.Carts.Where(c => c.UserId == null && c.UpdatedAt < cutoff).ExecuteDeleteAsync(ct);
    }
}
