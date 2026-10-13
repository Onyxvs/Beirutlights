using BeirutLights.Web.Options;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

/// <summary>
/// URLs into the existing WooCommerce store. Cart, checkout, payment, accounts and wishlist
/// keep running there unchanged; this site only links into them.
/// </summary>
public sealed class StoreLinks(IOptions<StoreOptions> options)
{
    private readonly string _base = options.Value.TrimmedBaseUrl;

    public string Cart => $"{_base}/cart/";
    public string Checkout => $"{_base}/checkout/";
    public string Account => $"{_base}/my-account/";
    public string Wishlist => $"{_base}/wishlist/";

    /// <summary>
    /// Standard WooCommerce add-to-cart request: adds the item to the shopper's store session
    /// and lands on the cart page.
    /// </summary>
    public string AddToCart(int productId, int quantity = 1) =>
        quantity > 1
            ? $"{_base}/cart/?add-to-cart={productId}&quantity={quantity}"
            : $"{_base}/cart/?add-to-cart={productId}";

    /// <summary>Form target for an add-to-cart form with a quantity field.</summary>
    public string CartFormAction => $"{_base}/cart/";
}
