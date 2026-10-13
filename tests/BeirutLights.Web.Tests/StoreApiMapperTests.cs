using BeirutLights.Web.Services;

namespace BeirutLights.Web.Tests;

public class StoreApiMapperTests
{
    private static readonly IReadOnlyList<Models.Product> Products =
        StoreApiMapper.MapProducts(TestPaths.Snapshot("catalog-products.json"));

    [Fact]
    public void Maps_every_product_in_the_snapshot()
    {
        Assert.Equal(14, Products.Count);
        Assert.All(Products, p =>
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Name));
            Assert.False(string.IsNullOrWhiteSpace(p.Slug));
            Assert.NotNull(p.MainImage);
            Assert.Equal("JOD", p.Price.CurrencyCode);
        });
    }

    [Fact]
    public void Converts_minor_units_and_keeps_store_currency_format()
    {
        var araqa = Products.Single(p => p.Id == 1798);
        Assert.Equal(2.75m, araqa.Price.Amount);
        Assert.Equal("د.ا 2.75", araqa.Price.Display);
        Assert.Equal("2.75", araqa.Price.Invariant);
    }

    [Fact]
    public void Decodes_html_entities_and_percent_encoded_slugs()
    {
        var hanging = Products.Single(p => p.Id == 2734);
        Assert.DoesNotContain("&#", hanging.Name);
        Assert.StartsWith("ماستر – ", hanging.Name);

        var beirut = Products.Single(p => p.Id == 1210);
        Assert.Equal("بيروت", beirut.Slug);
    }

    [Fact]
    public void Summary_drops_the_repeated_title_paragraph()
    {
        var beirut = Products.Single(p => p.Id == 1210);
        Assert.DoesNotContain(beirut.Summary, line => line == beirut.Name);
        Assert.Contains(beirut.Summary, line => line.Contains("ثلاث طبقات"));
    }

    [Fact]
    public void Maps_categories_with_counts()
    {
        var categories = StoreApiMapper.MapCategories(TestPaths.Snapshot("catalog-categories.json"));
        var face = Assert.Single(categories, c => c.Slug == "مناديل-وجه");
        Assert.Equal(11, face.Count);
    }

    [Theory]
    [InlineData("<p><strong>A</strong></p>\n<p>B<br />C</p>", new[] { "A", "B", "C" })]
    [InlineData("<p>x &amp; y</p>", new[] { "x & y" })]
    [InlineData("", new string[0])]
    public void HtmlToParagraphs_strips_markup(string html, string[] expected) =>
        Assert.Equal(expected, StoreApiMapper.HtmlToParagraphs(html));
}
