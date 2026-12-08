using BeirutLights.Web.Services;

namespace BeirutLights.Web.Models;

public sealed record ProductBeat(Product Product, SceneBeat Art);

public sealed record CategoryTile(Category Category, CategoryArt? Art, Product? CoverProduct);

public sealed record HomeViewModel(
    ProductBeat? Hero,
    IReadOnlyList<ProductBeat> Transformation,
    IReadOnlyList<CategoryTile> Categories,
    IReadOnlyList<Product> Featured,
    Product? EnvironmentProduct,
    IReadOnlyList<EnvironmentShot> Environments,
    int ProductCount,
    Product? PromoProduct = null,
    IReadOnlyList<Product>? Offers = null,
    HomeContent? Content = null);

public sealed record ShopViewModel(
    IReadOnlyList<Product> Products,
    IReadOnlyList<Category> Categories,
    Category? ActiveCategory,
    string? Query,
    string Sort,
    int TotalInScope);

public sealed record ProductDetailsViewModel(Product Product, IReadOnlyList<Product> Related);

public sealed record SeoMeta(
    string Title,
    string Description,
    string? CanonicalPath = null,
    string? ImageUrl = null,
    string OgType = "website",
    bool NoIndex = false);
