using System.Globalization;

namespace BeirutLights.Web.Models;

public sealed record ProductImage(
    string Src,
    string? Srcset,
    string? Sizes,
    string Thumbnail,
    string? ThumbnailSrcset,
    string Alt);

public sealed record CategoryRef(int Id, string Name, string Slug);

public sealed record Money(decimal Amount, string Prefix, string Suffix, string CurrencyCode)
{
    public string Display =>
        $"{Prefix}{Amount.ToString("0.00", CultureInfo.InvariantCulture)}{Suffix}".Trim();

    /// <summary>Machine-readable value for structured data (e.g. "2.75").</summary>
    public string Invariant => Amount.ToString("0.00", CultureInfo.InvariantCulture);
}

public sealed record Product
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Decoded slug (Arabic), identical to the WordPress permalink slug.</summary>
    public required string Slug { get; init; }
    public required string Permalink { get; init; }
    public string? Sku { get; init; }
    public required Money Price { get; init; }
    public required Money RegularPrice { get; init; }
    public bool OnSale { get; init; }
    public bool InStock { get; init; }
    public bool IsPurchasable { get; init; }
    public int? LowStockRemaining { get; init; }
    /// <summary>Plain-text paragraphs from the WooCommerce short description.</summary>
    public IReadOnlyList<string> Summary { get; init; } = [];
    /// <summary>Plain-text paragraphs from the WooCommerce long description.</summary>
    public IReadOnlyList<string> Description { get; init; } = [];
    public IReadOnlyList<ProductImage> Images { get; init; } = [];
    public IReadOnlyList<CategoryRef> Categories { get; init; } = [];

    public ProductImage? MainImage => Images.Count > 0 ? Images[0] : null;
    public string SummaryText => string.Join(" ", Summary);
}

public sealed record Category
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public required string Permalink { get; init; }
    public int Count { get; init; }
    public string? Description { get; init; }
}

public enum CatalogSource
{
    /// <summary>WooCommerce Store API.</summary>
    Live,
    /// <summary>The bundled WooCommerce snapshot (offline fallback).</summary>
    Snapshot,
    /// <summary>The store's own database.</summary>
    Database
}

public sealed record CatalogData(
    IReadOnlyList<Product> Products,
    IReadOnlyList<Category> Categories,
    CatalogSource Source,
    DateTimeOffset RetrievedAt);
