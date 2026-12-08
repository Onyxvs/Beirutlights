using BeirutLights.Web.Services;
using BeirutLights.Web.Models;
using BeirutLights.Web.Options;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Areas.Admin;

/// <summary>Formatting helpers for admin views.</summary>
public static class AdminText
{
    /// <summary>Amount in the store's price format, e.g. "د.ا 7.00".</summary>
    public static string M(this IOptions<CommerceOptions> o, decimal amount) =>
        new Money(amount, o.Value.PricePrefix, o.Value.PriceSuffix, o.Value.Currency).Display;

    /// <summary>Jordan date and time, e.g. 2026/11/13 16:05.</summary>
    public static string D(DateTime utc) => utc.ToStore().ToString("yyyy/MM/dd HH:mm");
}
