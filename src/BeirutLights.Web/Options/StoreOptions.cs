namespace BeirutLights.Web.Options;

/// <summary>
/// Connection to the existing WooCommerce store, which stays the system of record
/// for products, prices, stock, cart, checkout and customer accounts.
/// </summary>
public sealed class StoreOptions
{
    public const string SectionName = "Store";

    /// <summary>Public base URL of the WooCommerce site (no trailing slash).</summary>
    public string BaseUrl { get; set; } = "https://beirutlights.com";

    /// <summary>How long live catalog data is cached in memory.</summary>
    public int CacheMinutes { get; set; } = 10;

    /// <summary>How long the bundled snapshot is served before the live API is retried.</summary>
    public int FallbackRetryMinutes { get; set; } = 1;

    public int RequestTimeoutSeconds { get; set; } = 8;

    /// <summary>Skip the live API and serve the bundled App_Data snapshot only (tests, offline dev).</summary>
    public bool UseSnapshotOnly { get; set; }

    public string SnapshotProductsPath { get; set; } = "App_Data/catalog-products.json";
    public string SnapshotCategoriesPath { get; set; } = "App_Data/catalog-categories.json";

    public string TrimmedBaseUrl => BaseUrl.TrimEnd('/');
}
