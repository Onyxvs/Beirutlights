namespace BeirutLights.Web.Options;

public sealed class AnalyticsOptions
{
    public const string SectionName = "Analytics";

    /// <summary>Meta (Facebook) Pixel already used by the live site. Empty disables the snippet.</summary>
    public string? FacebookPixelId { get; set; }
}
