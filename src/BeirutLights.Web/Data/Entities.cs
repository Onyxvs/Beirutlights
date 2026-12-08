using Microsoft.AspNetCore.Identity;

namespace BeirutLights.Web.Data;

/// <summary>A customer or staff account (ASP.NET Core Identity). Profile fields are added as the account area grows.</summary>
public sealed class AppUser : IdentityUser
{
    public string? FullName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSignInAt { get; set; }

    public List<CustomerAddress> Addresses { get; set; } = [];
}

/// <summary>A saved delivery address in Jordan.</summary>
public sealed class CustomerAddress
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    /// <summary>Customer's own name for the address, e.g. "المنزل" or "العمل".</summary>
    public required string Label { get; set; }
    public required string RecipientName { get; set; }
    /// <summary>Normalised international form, e.g. +962791234567.</summary>
    public required string Phone { get; set; }
    public required string Governorate { get; set; }
    public required string City { get; set; }
    public required string Street { get; set; }
    public string? Building { get; set; }
    public string? Details { get; set; }
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A shopping cart: anonymous (identified by the bl.cart cookie) or owned by a signed-in customer.
/// Prices are never stored here; they are read from the product when the cart is shown or ordered.
/// </summary>
public sealed class Cart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? UserId { get; set; }
    public string? CouponCode { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<CartItem> Items { get; set; } = [];
}

public sealed class CartItem
{
    public int Id { get; set; }
    public Guid CartId { get; set; }
    public int ProductId { get; set; }
    public ProductEntity Product { get; set; } = null!;
    public int Quantity { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}

public enum CouponType
{
    /// <summary>Percentage off the subtotal (Amount = 10 → 10%).</summary>
    Percent = 0,
    /// <summary>A fixed amount off the subtotal, never more than the subtotal.</summary>
    FixedAmount = 1,
    /// <summary>Delivery is free.</summary>
    FreeShipping = 2
}

public sealed class Coupon
{
    public int Id { get; set; }
    /// <summary>Stored upper-case; customers may type it in any case.</summary>
    public required string Code { get; set; }
    public string? Description { get; set; }
    public CouponType Type { get; set; }
    public decimal Amount { get; set; }
    public decimal? MinimumSubtotal { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    /// <summary>Total number of orders that may use the coupon (counted when orders are placed).</summary>
    public int? UsageLimit { get; set; }
    public int UsedCount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum OrderStatus
{
    /// <summary>Placed by the customer, not yet confirmed by the store.</summary>
    Pending = 0,
    Confirmed = 1,
    Processing = 2,
    Shipped = 3,
    Delivered = 4,
    Cancelled = 5
}

public enum PaymentMethod
{
    CashOnDelivery = 0
}

public enum PaymentStatus
{
    Unpaid = 0,
    Paid = 1,
    Refunded = 2
}

/// <summary>
/// A placed order. Customer, address, product names and prices are copied in at checkout, so the order
/// stays correct when products, prices or the customer's account change later.
/// </summary>
public sealed class Order
{
    public int Id { get; set; }
    /// <summary>Customer-facing number, e.g. BL-100042.</summary>
    public string Number { get; set; } = "";
    /// <summary>Unguessable key in the guest order link (/orders/{number}?key=…).</summary>
    public Guid AccessKey { get; set; } = Guid.NewGuid();
    public string? UserId { get; set; }

    public required string CustomerName { get; set; }
    public required string Email { get; set; }
    public required string Phone { get; set; }

    public required string Governorate { get; set; }
    public required string City { get; set; }
    public required string Street { get; set; }
    public string? Building { get; set; }
    public string? AddressDetails { get; set; }
    public string? CustomerNote { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CashOnDelivery;
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;

    public string Currency { get; set; } = "JOD";
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal ShippingFee { get; set; }
    public decimal Total { get; set; }
    public string? CouponCode { get; set; }
    /// <summary>Internal note for staff; never shown to the customer.</summary>
    public string? StaffNote { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<OrderItem> Items { get; set; } = [];
    public List<OrderStatusEvent> History { get; set; } = [];
}

public sealed class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public required string ProductName { get; set; }
    public string? Sku { get; set; }
    public string? ImageUrl { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class OrderStatusEvent
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public OrderStatus Status { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class WishlistItem
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public int ProductId { get; set; }
    public ProductEntity Product { get; set; } = null!;
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>An in-account message (order updates); unread until the customer opens the notifications page.</summary>
public sealed class Notification
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public required string Title { get; set; }
    public string? Body { get; set; }
    /// <summary>Site-relative link, e.g. the order page.</summary>
    public string? Url { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}

/// <summary>Who did what in the admin (orders, catalog, coupons, settings, staff).</summary>
public sealed class AdminAuditEntry
{
    public int Id { get; set; }
    public string? UserId { get; set; }
    public required string UserEmail { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A store setting edited in the admin (JSON value), overriding appsettings.json.</summary>
public sealed class StoreSetting
{
    public required string Key { get; set; }
    public required string Value { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public enum StockStatus
{
    InStock = 0,
    OutOfStock = 1,
    OnBackorder = 2
}

public sealed class CategoryEntity
{
    /// <summary>For imported categories this is the WooCommerce term ID, so existing links keep working.</summary>
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>Decoded (Arabic) slug, identical to the WordPress permalink slug.</summary>
    public required string Slug { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsVisible { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<ProductCategory> Products { get; set; } = [];
}

public sealed class ProductEntity
{
    /// <summary>For imported products this is the WooCommerce product ID (cart links and URLs stay stable).</summary>
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public string? Sku { get; set; }

    public decimal RegularPrice { get; set; }
    /// <summary>When set and lower than <see cref="RegularPrice"/>, the product is on sale.</summary>
    public decimal? SalePrice { get; set; }

    /// <summary>Plain-text paragraphs separated by blank lines.</summary>
    public string? ShortDescription { get; set; }
    public string? Description { get; set; }

    public StockStatus StockStatus { get; set; } = StockStatus.InStock;
    /// <summary>Null = stock is not tracked for this product.</summary>
    public int? StockQuantity { get; set; }
    public bool IsPurchasable { get; set; } = true;
    public bool IsPublished { get; set; } = true;
    public bool IsFeatured { get; set; }
    public int SortOrder { get; set; }

    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public int TotalSales { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<ProductImageEntity> Images { get; set; } = [];
    public List<ProductCategory> Categories { get; set; } = [];

    public decimal EffectivePrice => SalePrice is { } sale && sale < RegularPrice ? sale : RegularPrice;
    public bool OnSale => SalePrice is { } sale && sale < RegularPrice;
}

public sealed class ProductImageEntity
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public required string Url { get; set; }
    public string? Srcset { get; set; }
    public required string ThumbnailUrl { get; set; }
    public string? ThumbnailSrcset { get; set; }
    public string Alt { get; set; } = "";
    public int SortOrder { get; set; }
}

public sealed class ProductCategory
{
    public int ProductId { get; set; }
    public ProductEntity Product { get; set; } = null!;
    public int CategoryId { get; set; }
    public CategoryEntity Category { get; set; } = null!;
    /// <summary>Order of the category on the product (the first one is the primary category).</summary>
    public int Position { get; set; }
}
