using BeirutLights.Web.Options;
using BeirutLights.Web.Services;

namespace BeirutLights.Web.Tests;

public class HelperTests
{
    private static StoreLinks Links(bool nativeCart) => new(
        Microsoft.Extensions.Options.Options.Create(new StoreOptions { BaseUrl = "https://beirutlights.com/" }),
        Microsoft.Extensions.Options.Options.Create(new CommerceOptions { NativeCart = nativeCart }));

    [Fact]
    public void Add_to_cart_links_target_the_woocommerce_cart_until_the_native_cart_is_on()
    {
        var woo = Links(nativeCart: false);
        Assert.Equal("https://beirutlights.com/cart/?add-to-cart=1798", woo.AddToCart(1798));
        Assert.Equal("https://beirutlights.com/cart/?add-to-cart=1798&quantity=3", woo.AddToCart(1798, 3));
        Assert.Equal("https://beirutlights.com/cart/", woo.Cart);
        Assert.Equal("/account/", woo.Account); // native customer accounts (platform phase 2)

        var native = Links(nativeCart: true);
        Assert.Equal("/cart/add/?add-to-cart=1798", native.AddToCart(1798));
        Assert.Equal("/cart/add/?add-to-cart=1798&quantity=3", native.AddToCart(1798, 3));
        Assert.Equal("/cart/", native.Cart);
        Assert.Equal("/cart/add/", native.CartFormAction);
    }

    [Fact]
    public void Store_time_is_jordan_time_whatever_the_server_zone()
    {
        // Jordan has been on UTC+3 all year since 2022.
        var utc = new DateTime(2026, 11, 13, 21, 30, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 11, 14, 0, 30, 0), StoreTime.ToStore(utc));
        Assert.Equal(utc, StoreTime.FromStore(new DateTime(2026, 11, 14, 0, 30, 0)));
    }

    [Theory]
    [InlineData("/my-account/", "", "/account/", true)]
    [InlineData("/my-account/orders/", "", "/account/orders/", true)]
    [InlineData("/my-account/view-order/123/", "", "/account/orders/", true)]
    [InlineData("/my-account/edit-address/billing/", "", "/account/addresses/", true)]
    [InlineData("/wishlist/", "", "/account/wishlist/", true)]
    [InlineData("/wp-admin/", "", "/admin/", false)]
    [InlineData("/wp-login.php", "", "/admin/", false)]
    [InlineData("/shop/page/2/", "", "/shop/", true)]
    [InlineData("/product-category/%D8%B9%D8%B1%D9%88%D8%B6/page/3/", "", "/product-category/%D8%B9%D8%B1%D9%88%D8%B6/", true)]
    [InlineData("/cart/", "?add-to-cart=510", "/cart/add/?add-to-cart=510", false)]
    [InlineData("/", "?add-to-cart=510&quantity=3", "/cart/add/?add-to-cart=510&quantity=3", false)]
    public void Old_wordpress_urls_redirect_to_the_new_pages(string path, string query, string expected, bool permanent)
    {
        var parsed = new Microsoft.AspNetCore.Http.QueryCollection(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query));
        Assert.Equal((expected, permanent), LegacyRedirects.Resolve(path, parsed, nativeCart: true));
    }

    [Theory]
    [InlineData("/shop/", "")]
    [InlineData("/cart/add/", "?add-to-cart=510")]
    [InlineData("/product/%d8%a8%d9%8a%d8%b1%d9%88%d8%aa/", "")]
    public void Current_urls_are_not_redirected(string path, string query)
    {
        var parsed = new Microsoft.AspNetCore.Http.QueryCollection(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query));
        Assert.Null(LegacyRedirects.Resolve(path, parsed, nativeCart: true));
        // With the WooCommerce cart still in use, add-to-cart links are left to WooCommerce.
        Assert.Null(LegacyRedirects.Resolve("/", new Microsoft.AspNetCore.Http.QueryCollection(
            Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery("?add-to-cart=510")), nativeCart: false));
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

        Assert.True(File.Exists(Path.Combine(root, "images", "texture", "paper-fibres-ink.webp")));

        var promo = SceneArt.Promo;
        foreach (var file in new[] { promo.HdSrc, promo.Src, promo.MobileSrc, promo.LargePoster, promo.Poster, promo.MobilePoster })
            Assert.True(File.Exists(Path.Combine(root, file.TrimStart('/'))), $"Missing {file}");
    }

    [Fact]
    public void Every_catalog_image_from_wordpress_is_bundled_locally()
    {
        // This site replaces WordPress on beirutlights.com, so wp-content/uploads must be served from wwwroot.
        var root = Path.Combine(TestPaths.WebProject, "wwwroot");
        using var snapshot = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(TestPaths.WebProject, "App_Data", "catalog-products.json")));

        // Every string value in the snapshot (image src, thumbnail and srcset entries), decoded by the JSON parser.
        var strings = new List<string>();
        void Walk(System.Text.Json.JsonElement e)
        {
            switch (e.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Object: foreach (var p in e.EnumerateObject()) Walk(p.Value); break;
                case System.Text.Json.JsonValueKind.Array: foreach (var i in e.EnumerateArray()) Walk(i); break;
                case System.Text.Json.JsonValueKind.String: strings.Add(e.GetString()!); break;
            }
        }
        Walk(snapshot.RootElement);

        var urls = strings
            .SelectMany(s => System.Text.RegularExpressions.Regex.Matches(s,
                @"https?://(?:www\.)?beirutlights\.com(/wp-content/uploads/[^""\s,]+)"))
            .Select(m => Uri.UnescapeDataString(m.Groups[1].Value))
            .Distinct()
            .ToList();

        Assert.NotEmpty(urls);
        foreach (var path in urls)
            Assert.True(File.Exists(Path.Combine(root, path.TrimStart('/'))), $"Missing {path}");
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
