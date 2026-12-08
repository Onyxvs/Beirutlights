namespace BeirutLights.Web.Options;

public enum CatalogSourceMode
{
    /// <summary>The store's own database (WooCommerce is only an import source).</summary>
    Database,
    /// <summary>Read the catalog live from the WooCommerce Store API, as before the platform migration.</summary>
    WooCommerce
}

/// <summary>
/// Where the catalog comes from, and the connection to the WooCommerce store it was migrated from
/// (still used for importing, and for cart/checkout links until the native checkout replaces them).
/// </summary>
public sealed class StoreOptions
{
    public const string SectionName = "Store";

    public CatalogSourceMode Source { get; set; } = CatalogSourceMode.Database;

    /// <summary>When the database has no products at startup, import them from WooCommerce (or the snapshot).</summary>
    public bool SeedEmptyDatabase { get; set; } = true;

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
