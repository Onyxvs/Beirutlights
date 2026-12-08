using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.ViewComponents;

/// <summary>Item count on the header cart icon (native cart only; WooCommerce's count isn't reachable from here).</summary>
public sealed class CartBadgeViewComponent(CartService cart, IOptions<CommerceOptions> commerce) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (!commerce.Value.NativeCart) return Content("");
        var count = await cart.GetItemCountAsync(HttpContext.RequestAborted);
        return count == 0
            ? Content("")
            : new Microsoft.AspNetCore.Mvc.ViewComponents.HtmlContentViewComponentResult(
                new Microsoft.AspNetCore.Html.HtmlString(
                    $"<span class=\"cart-badge\" aria-hidden=\"true\">{(count > 99 ? "99+" : count.ToString())}</span>"));
    }
}
