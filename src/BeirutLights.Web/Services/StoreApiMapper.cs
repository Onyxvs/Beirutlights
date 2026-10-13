using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using BeirutLights.Web.Models;

namespace BeirutLights.Web.Services;

/// <summary>Maps raw WooCommerce Store API JSON into the site's catalog models.</summary>
public static partial class StoreApiMapper
{
    public static IReadOnlyList<Product> MapProducts(string json)
    {
        var dtos = JsonSerializer.Deserialize<List<StoreProductDto>>(json) ?? [];
        return dtos.Where(d => d.Id > 0 && !string.IsNullOrWhiteSpace(d.Name)).Select(MapProduct).ToList();
    }

    public static IReadOnlyList<Category> MapCategories(string json)
    {
        var dtos = JsonSerializer.Deserialize<List<StoreCategoryDto>>(json) ?? [];
        return dtos
            .Where(d => d.Id > 0 && !string.IsNullOrWhiteSpace(d.Name))
            .Select(d => new Category
            {
                Id = d.Id,
                Name = Decode(d.Name),
                Slug = DecodeSlug(d.Slug),
                Permalink = d.Permalink ?? "",
                Count = d.Count,
                Description = HtmlToParagraphs(d.Description).FirstOrDefault()
            })
            .ToList();
    }

    private static Product MapProduct(StoreProductDto d)
    {
        var name = Decode(d.Name);
        var prices = d.Prices ?? new StorePricesDto();
        var summary = HtmlToParagraphs(d.ShortDescription, dropIfEquals: name);
        var description = HtmlToParagraphs(d.Description, dropIfEquals: name);

        return new Product
        {
            Id = d.Id,
            Name = name,
            Slug = DecodeSlug(d.Slug),
            Permalink = d.Permalink ?? "",
            Sku = string.IsNullOrWhiteSpace(d.Sku) ? null : d.Sku,
            Price = ToMoney(prices.Price, prices),
            RegularPrice = ToMoney(prices.RegularPrice ?? prices.Price, prices),
            OnSale = d.OnSale,
            InStock = d.IsInStock,
            IsPurchasable = d.IsPurchasable,
            LowStockRemaining = d.LowStockRemaining,
            Summary = summary.Count > 0 ? summary : description.Take(1).ToList(),
            Description = description.Count > 0 ? description : summary,
            Images = (d.Images ?? [])
                .Where(i => !string.IsNullOrWhiteSpace(i.Src))
                .Select(i => new ProductImage(
                    i.Src!,
                    NullIfEmpty(i.Srcset),
                    NullIfEmpty(i.Sizes),
                    i.Thumbnail ?? i.Src!,
                    NullIfEmpty(i.ThumbnailSrcset),
                    string.IsNullOrWhiteSpace(i.Alt) ? name : Decode(i.Alt)))
                .ToList(),
            Categories = (d.Categories ?? [])
                .Select(c => new CategoryRef(c.Id, Decode(c.Name), DecodeSlug(c.Slug)))
                .ToList()
        };
    }

    /// <summary>Store API prices are integer strings in the currency's minor unit ("275" = 2.75 JOD).</summary>
    private static Money ToMoney(string? minorUnits, StorePricesDto prices)
    {
        decimal.TryParse(minorUnits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var raw);
        var amount = raw / (decimal)Math.Pow(10, Math.Clamp(prices.CurrencyMinorUnit, 0, 6));
        return new Money(amount, prices.CurrencyPrefix ?? "", prices.CurrencySuffix ?? "", prices.CurrencyCode ?? "");
    }

    /// <summary>Turns WordPress HTML into trimmed, entity-decoded plain-text paragraphs.</summary>
    public static IReadOnlyList<string> HtmlToParagraphs(string? html, string? dropIfEquals = null)
    {
        if (string.IsNullOrWhiteSpace(html)) return [];

        var text = BlockBreak().Replace(html, "\n");
        text = Tags().Replace(text, "");
        text = WebUtility.HtmlDecode(text);

        return text.Split('\n')
            .Select(l => Whitespace().Replace(l, " ").Trim())
            .Where(l => l.Length > 0)
            .Where(l => dropIfEquals is null || !string.Equals(l, dropIfEquals, StringComparison.Ordinal))
            .ToList();
    }

    public static string Decode(string? value) =>
        Whitespace().Replace(WebUtility.HtmlDecode(value ?? ""), " ").Trim();

    public static string DecodeSlug(string? slug) =>
        string.IsNullOrEmpty(slug) ? "" : Uri.UnescapeDataString(slug);

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    [GeneratedRegex(@"<\s*(br|/p|/li|/h[1-6]|/div)\s*[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockBreak();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
