using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BeirutLights.Web.Tests;

/// <summary>
/// In production HTTPS is forced only on the site's own domain: a temporary hosting address without a certificate
/// (e.g. onyxvs-001-site7.ctempurl.com) must still open over plain HTTP.
/// </summary>
public sealed class HttpsRedirectTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"beirutlights-https-{Guid.NewGuid():N}");
    private readonly WebApplicationFactory<Program> _factory;

    public HttpsRedirectTests()
    {
        Directory.CreateDirectory(_root);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Store", $"Data Source={Path.Combine(_root, "store.db")}");
            b.UseSetting("Database:Provider", "Sqlite"); // never the developer's PostgreSQL
            b.UseSetting("Storage:UploadsPath", Path.Combine(_root, "uploads"));
            b.UseSetting("Store:UseSnapshotOnly", "true");
            b.UseSetting("Analytics:FacebookPixelId", "");
            b.UseSetting("https_port", "443"); // as IIS reports it for a site with an HTTPS binding
            b.UseEnvironment("Production");
        });
    }

    private HttpClient Client(string host) =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri($"http://{host}/") });

    [Theory]
    [InlineData("onyxvs-001-site7.ctempurl.com")]
    [InlineData("localhost")]
    public async Task Other_addresses_are_served_over_http(string host)
    {
        var response = await Client(host).GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Theory]
    [InlineData("beirutlights.com")]
    [InlineData("www.beirutlights.com")]
    public async Task The_own_domain_is_redirected_to_https(string host)
    {
        var response = await Client(host).GetAsync("/shop/");
        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal($"https://{host}/shop/", response.Headers.Location?.ToString());
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
