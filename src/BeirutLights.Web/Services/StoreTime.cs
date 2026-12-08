namespace BeirutLights.Web.Services;

/// <summary>
/// The store's clock: Jordan time (Asia/Amman), whatever time zone the server runs in. Timestamps are stored in UTC;
/// "today", dashboard days, coupon dates and every displayed date use this zone.
/// </summary>
public static class StoreTime
{
    public static readonly TimeZoneInfo Zone = Find();

    private static TimeZoneInfo Find()
    {
        foreach (var id in new[] { "Asia/Amman", "Jordan Standard Time" })
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)) return zone;
        return TimeZoneInfo.Local;
    }

    /// <summary>A stored (UTC) timestamp in Jordan time.</summary>
    public static DateTime ToStore(this DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>A Jordan wall-clock time (e.g. typed into a form) as UTC for storage.</summary>
    public static DateTime FromStore(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);

    public static DateTime Now => DateTime.UtcNow.ToStore();
}
