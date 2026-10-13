using BeirutLights.Web.Options;
using BeirutLights.Web.Services;

namespace BeirutLights.Web.Tests;

public class HelperTests
{
    [Fact]
    public void Add_to_cart_links_target_the_woocommerce_cart()
    {
        var links = new StoreLinks(Microsoft.Extensions.Options.Options.Create(new StoreOptions { BaseUrl = "https://beirutlights.com/" }));
        Assert.Equal("https://beirutlights.com/cart/?add-to-cart=1798", links.AddToCart(1798));
        Assert.Equal("https://beirutlights.com/cart/?add-to-cart=1798&quantity=3", links.AddToCart(1798, 3));
        Assert.Equal("https://beirutlights.com/my-account/", links.Account);
    }

    [Theory]
    [InlineData(1, "منتج واحد")]
    [InlineData(2, "منتجان")]
    [InlineData(4, "٤ منتجات")]
    [InlineData(11, "١١ منتجًا")]
    public void Arabic_product_counts_agree_with_number(int n, string expected) =>
        Assert.Equal(expected, ArabicText.ProductCount(n));

    [Fact]
    public void Site_urls_keep_wordpress_permalink_structure()
    {
        Assert.Equal("/product/%D8%A8%D9%8A%D8%B1%D9%88%D8%AA/", SiteUrls.Product("بيروت"));
        Assert.Equal("/product-category/%D8%B9%D8%B1%D9%88%D8%B6/", SiteUrls.Category("عروض"));
    }

    [Fact]
    public void Every_scene_image_referenced_by_the_homepage_exists()
    {
        var root = Path.Combine(TestPaths.WebProject, "wwwroot");
        var images = new[] { SceneArt.Hero.Image }
            .Concat(SceneArt.Transformation.Select(b => b.Image))
            .Concat(SceneArt.Categories.Select(c => c.Image))
            .Concat(SceneArt.Environments.Select(e => e.Image));

        foreach (var image in images)
            foreach (var w in image.Widths)
                Assert.True(File.Exists(Path.Combine(root, image.Src(w).TrimStart('/'))), $"Missing {image.Src(w)}");

        foreach (var floater in SceneArt.HeroFloaters.Concat(SceneArt.FinaleFloaters))
            Assert.True(File.Exists(Path.Combine(root, floater.Src.TrimStart('/'))), $"Missing {floater.Src}");

        Assert.True(File.Exists(Path.Combine(root, "images", "texture", "paper-fibres.webp")));

        var promo = SceneArt.Promo;
        foreach (var file in new[] { promo.HdSrc, promo.Src, promo.MobileSrc, promo.LargePoster, promo.Poster, promo.MobilePoster })
            Assert.True(File.Exists(Path.Combine(root, file.TrimStart('/'))), $"Missing {file}");
    }

    [Fact]
    public void Scene_palettes_are_complete_hex_colours()
    {
        var palettes = new[] { SceneArt.Hero.Palette, SceneArt.HeroCloseUp, SceneArt.Finale }
            .Concat(SceneArt.Transformation.Select(b => b.Palette))
            .Concat(SceneArt.Environments.Select(e => e.Palette));

        foreach (var p in palettes)
        {
            foreach (var colour in new[] { p.Base1, p.Base2, p.C1, p.C2, p.C3, p.C4 })
                Assert.Matches("^#[0-9a-f]{6}$", colour);
            Assert.Equal(6, p.CssVars.Split(';').Length);
        }
    }
}
