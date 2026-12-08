using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace BeirutLights.Web.Services;

/// <summary>
/// Old WordPress / WooCommerce addresses that bookmarks, emails and search results still point to,
/// mapped onto this site once it replaces WordPress on the same domain. Product, category, shop,
/// about and contact URLs already match and need no mapping.
/// </summary>
public static partial class LegacyRedirects
{
    /// <summary>Where an old URL should go, and whether the move is permanent; null when the URL is not a legacy one.</summary>
    public static (string Location, bool Permanent)? Resolve(string path, IQueryCollection query, bool nativeCart)
    {
        var p = path.ToLowerInvariant().TrimEnd('/') + "/";

        // WooCommerce "add to cart" links (?add-to-cart=ID on any page) go to the native cart.
        if (nativeCart && int.TryParse(query["add-to-cart"], out var productId) && productId > 0 && p != "/cart/add/")
        {
            var target = QueryHelpers.AddQueryString("/cart/add/", "add-to-cart", productId.ToString());
            if (int.TryParse(query["quantity"], out var quantity) && quantity > 1)
                target = QueryHelpers.AddQueryString(target, "quantity", quantity.ToString());
            return (target, false);
        }

        if (p.StartsWith("/my-account/orders/") || p.StartsWith("/my-account/view-order/")) return ("/account/orders/", true);
        if (p.StartsWith("/my-account/edit-address/")) return ("/account/addresses/", true);
        if (p.StartsWith("/my-account/lost-password/")) return ("/account/forgot-password/", true);
        if (p.StartsWith("/my-account/")) return ("/account/", true);
        if (p == "/wishlist/") return ("/account/wishlist/", true);
        if (p.StartsWith("/wp-admin/") || p == "/wp-login.php/") return ("/admin/", false);

        // Paged listings (/shop/page/2/, /product-category/x/page/2/): the new listings are a single page.
        var paged = PagedListing().Match(path);
        if (paged.Success) return (paged.Groups["base"].Value + "/", true);

        return null;
    }

    [GeneratedRegex(@"^(?<base>/(?:shop|product-category/[^/]+))/page/\d+/?$", RegexOptions.IgnoreCase)]
    private static partial Regex PagedListing();
}
