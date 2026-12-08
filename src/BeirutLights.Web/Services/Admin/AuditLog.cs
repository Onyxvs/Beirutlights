using System.Security.Claims;
using BeirutLights.Web.Data;

namespace BeirutLights.Web.Services.Admin;

/// <summary>Records admin actions (saved with the caller's SaveChanges).</summary>
public sealed class AuditLog(StoreDbContext db, IHttpContextAccessor http)
{
    public void Add(string action, string entityType, object? entityId, string? details = null)
    {
        var user = http.HttpContext?.User;
        db.AuditLog.Add(new AdminAuditEntry
        {
            UserId = user?.FindFirstValue(ClaimTypes.NameIdentifier),
            UserEmail = user?.FindFirstValue(ClaimTypes.Email) ?? user?.Identity?.Name ?? "system",
            Action = action,
            EntityType = entityType,
            EntityId = entityId?.ToString(),
            Details = details is { Length: > 2000 } ? details[..2000] : details
        });
    }

    /// <summary>Adds the entry and saves it on its own (for actions that saved through another service).</summary>
    public async Task WriteAsync(string action, string entityType, object? entityId, string? details = null, CancellationToken ct = default)
    {
        Add(action, entityType, entityId, details);
        await db.SaveChangesAsync(ct);
    }
}
