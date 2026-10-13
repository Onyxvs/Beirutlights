using System.Text.Json.Serialization;

namespace BeirutLights.Web.Services;

// Subset of the public WooCommerce Store API (wc/store/v1) response shapes.

internal sealed class StoreProductDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("slug")] public string? Slug { get; set; }
    [JsonPropertyName("permalink")] public string? Permalink { get; set; }
    [JsonPropertyName("sku")] public string? Sku { get; set; }
    [JsonPropertyName("short_description")] public string? ShortDescription { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("on_sale")] public bool OnSale { get; set; }
    [JsonPropertyName("prices")] public StorePricesDto? Prices { get; set; }
    [JsonPropertyName("images")] public List<StoreImageDto>? Images { get; set; }
    [JsonPropertyName("categories")] public List<StoreCategoryRefDto>? Categories { get; set; }
    [JsonPropertyName("is_purchasable")] public bool IsPurchasable { get; set; }
    [JsonPropertyName("is_in_stock")] public bool IsInStock { get; set; }
    [JsonPropertyName("low_stock_remaining")] public int? LowStockRemaining { get; set; }
}

internal sealed class StorePricesDto
{
    [JsonPropertyName("price")] public string? Price { get; set; }
    [JsonPropertyName("regular_price")] public string? RegularPrice { get; set; }
    [JsonPropertyName("currency_code")] public string? CurrencyCode { get; set; }
    [JsonPropertyName("currency_minor_unit")] public int CurrencyMinorUnit { get; set; }
    [JsonPropertyName("currency_prefix")] public string? CurrencyPrefix { get; set; }
    [JsonPropertyName("currency_suffix")] public string? CurrencySuffix { get; set; }
}

internal sealed class StoreImageDto
{
    [JsonPropertyName("src")] public string? Src { get; set; }
    [JsonPropertyName("thumbnail")] public string? Thumbnail { get; set; }
    [JsonPropertyName("srcset")] public string? Srcset { get; set; }
    [JsonPropertyName("sizes")] public string? Sizes { get; set; }
    [JsonPropertyName("thumbnail_srcset")] public string? ThumbnailSrcset { get; set; }
    [JsonPropertyName("alt")] public string? Alt { get; set; }
}

internal sealed class StoreCategoryRefDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("slug")] public string? Slug { get; set; }
}

internal sealed class StoreCategoryDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("slug")] public string? Slug { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("permalink")] public string? Permalink { get; set; }
}
