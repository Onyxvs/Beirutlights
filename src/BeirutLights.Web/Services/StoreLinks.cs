using BeirutLights.Web.Options;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

/// <summary>
/// Shopping URLs. Cart, checkout and wishlist still run on the WooCommerce store until the native cart and
/// checkout replace them (platform phases 3–5); customer accounts are already native.
/// </summary>
public sealed class StoreLinks(IOptions<StoreOptions> options, IOptions<CommerceOptions> commerce)
{
    private readonly string _base = options.Value.TrimmedBaseUrl;
    private readonly bool _native = commerce.Value.NativeCart;

    public string Cart => _native ? "/cart/" : $"{_base}/cart/";
    public string Checkout => $"{_base}/checkout/";
    /// <summary>The store's own customer account area (no longer WooCommerce's /my-account/).</summary>
    public string Account => "/account/";
    /// <summary>The store's own wishlist in the customer account (no longer WooCommerce's).</summary>
    public string Wishlist => "/account/wishlist/";

    /// <summary>
    /// Add-to-cart link. Same query shape for both carts (add-to-cart=ID&amp;quantity=N): the native cart's
    /// /cart/add/ endpoint accepts WooCommerce's parameters, so forms and links work unchanged.
    /// </summary>
    public string AddToCart(int productId, int quantity = 1)
    {
        var target = _native ? "/cart/add/" : $"{_base}/cart/";
        return quantity > 1
            ? $"{target}?add-to-cart={productId}&quantity={quantity}"
            : $"{target}?add-to-cart={productId}";
    }

    /// <summary>Target of the product page's add-to-cart form (GET, fields add-to-cart and quantity).</summary>
    public string CartFormAction => _native ? "/cart/add/" : $"{_base}/cart/";
}
