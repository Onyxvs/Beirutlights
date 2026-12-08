using System.ComponentModel.DataAnnotations;
using BeirutLights.Web.Data;

namespace BeirutLights.Web.Areas.Admin.Models;

public sealed class ProductInput
{
    [Required(ErrorMessage = "أدخل اسم المنتج.")]
    [StringLength(300, ErrorMessage = "الاسم طويل جدًا.")]
    public string Name { get; set; } = "";

    /// <summary>Empty → generated from the name.</summary>
    [StringLength(300)]
    public string? Slug { get; set; }

    [StringLength(100)]
    public string? Sku { get; set; }

    [Range(0, 100000, ErrorMessage = "أدخل سعرًا صحيحًا.")]
    public decimal RegularPrice { get; set; }

    [Range(0, 100000, ErrorMessage = "أدخل سعرًا صحيحًا.")]
    public decimal? SalePrice { get; set; }

    [StringLength(4000)] public string? ShortDescription { get; set; }
    [StringLength(20000)] public string? Description { get; set; }

    public StockStatus StockStatus { get; set; } = StockStatus.InStock;

    /// <summary>Empty = stock not tracked.</summary>
    [Range(0, 1000000, ErrorMessage = "أدخل كمية صحيحة.")]
    public int? StockQuantity { get; set; }

    public bool IsPublished { get; set; } = true;
    public bool IsPurchasable { get; set; } = true;
    public bool IsFeatured { get; set; }
    public int SortOrder { get; set; }

    public List<int> CategoryIds { get; set; } = [];
    /// <summary>Existing image IDs to delete.</summary>
    public List<int> RemoveImageIds { get; set; } = [];
    /// <summary>Existing image to show first.</summary>
    public int? MainImageId { get; set; }
}

public sealed record ProductFormModel(ProductInput Input, int? Id, IReadOnlyList<CategoryEntity> Categories, IReadOnlyList<ProductImageEntity> Images);

public sealed record ProductListModel(IReadOnlyList<ProductEntity> Products, IReadOnlyList<CategoryEntity> Categories, string? Query, string? Filter, int? CategoryId);

public sealed class CategoryInput
{
    [Required(ErrorMessage = "أدخل اسم الفئة.")]
    [StringLength(200)]
    public string Name { get; set; } = "";
    [StringLength(200)] public string? Slug { get; set; }
    [StringLength(2000)] public string? Description { get; set; }
    public bool IsVisible { get; set; } = true;
    public int SortOrder { get; set; }
}

public sealed record CategoryListItem(CategoryEntity Category, int ProductCount);

public sealed class CouponInput
{
    [Required(ErrorMessage = "أدخل رمز الخصم.")]
    [RegularExpression("^[A-Za-z0-9_-]{3,50}$", ErrorMessage = "الرمز: 3–50 حرفًا إنجليزيًا أو رقمًا (و - _ مسموحة).")]
    public string Code { get; set; } = "";
    [StringLength(300)] public string? Description { get; set; }
    public CouponType Type { get; set; } = CouponType.Percent;
    [Range(0, 100000, ErrorMessage = "أدخل قيمة صحيحة.")] public decimal Amount { get; set; }
    [Range(0, 100000, ErrorMessage = "أدخل قيمة صحيحة.")] public decimal? MinimumSubtotal { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    [Range(1, 1000000, ErrorMessage = "أدخل عددًا صحيحًا.")] public int? UsageLimit { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed record CustomerListItem(AppUser User, int Orders, decimal Spent, bool LockedOut, IReadOnlyList<string> Roles);

public sealed record CustomerDetailsModel(AppUser User, IReadOnlyList<Order> Orders, IReadOnlyList<CustomerAddress> Addresses, bool LockedOut, IReadOnlyList<string> Roles);

public sealed record StaffMember(AppUser User, IReadOnlyList<string> Roles);
