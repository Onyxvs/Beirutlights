using System.Text;
using System.Xml;
using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Controllers;

/// <summary>
/// robots.txt and sitemap.xml, which WordPress used to serve. The sitemap lists the public pages,
/// every category and every published product from the store's own catalog.
/// </summary>
public sealed class SeoController(ICatalogService catalog, IOptionsSnapshot<BrandOptions> brand) : Controller
{
    private string Site => brand.Value.SiteUrl.TrimEnd('/');

    [HttpGet("/robots.txt")]
    public IActionResult Robots() => Content(
        $"""
        User-agent: *
        Disallow: /admin/
        Disallow: /account/
        Disallow: /cart/
        Disallow: /checkout/
        Disallow: /orders/
        Disallow: /notifications/

        Sitemap: {Site}/sitemap.xml

        """, "text/plain", Encoding.UTF8);

    [HttpGet("/sitemap.xml")]
    [HttpGet("/sitemap_index.xml")] // the address Yoast (WordPress) registered with search engines
    public async Task<IActionResult> Sitemap(CancellationToken ct)
    {
        var data = await catalog.GetCatalogAsync(ct);
        var urls = new List<string> { "/", SiteUrls.Shop, SiteUrls.About, SiteUrls.Contact };
        urls.AddRange(data.Categories.Where(c => c.Count > 0).Select(SiteUrls.Category));
        urls.AddRange(data.Products.Select(SiteUrls.Product));

        var sb = new StringBuilder();
        using (var xml = XmlWriter.Create(sb, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true }))
        {
            xml.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");
            foreach (var url in urls.Distinct())
            {
                xml.WriteStartElement("url");
                xml.WriteElementString("loc", Site + url);
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        return Content("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + sb, "application/xml", Encoding.UTF8);
    }
}
