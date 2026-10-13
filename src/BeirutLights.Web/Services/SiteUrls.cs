using BeirutLights.Web.Models;

namespace BeirutLights.Web.Services;

/// <summary>Site-relative URLs, using the same permalink structure as the WordPress store.</summary>
public static class SiteUrls
{
    public const string Shop = "/shop/";
    public const string About = "/about-us/";
    public const string Contact = "/contact/";

    public static string Product(Product p) => Product(p.Slug);
    public static string Product(string slug) => $"/product/{Uri.EscapeDataString(slug)}/";
    public static string Category(string slug) => $"/product-category/{Uri.EscapeDataString(slug)}/";
    public static string Category(Category c) => Category(c.Slug);
    public static string Category(CategoryRef c) => Category(c.Slug);
}
