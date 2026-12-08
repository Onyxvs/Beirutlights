using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Data;

/// <summary>The store's own database: catalog now; accounts, carts, orders and admin data in later phases.</summary>
public class StoreDbContext : IdentityDbContext<AppUser>
{
    public StoreDbContext(DbContextOptions<StoreDbContext> options) : base(options) { }

    /// <summary>For <see cref="PostgresStoreDbContext"/>, which keeps its own migrations.</summary>
    protected StoreDbContext(DbContextOptions options) : base(options) { }

    public DbSet<CategoryEntity> Categories => Set<CategoryEntity>();
    public DbSet<ProductEntity> Products => Set<ProductEntity>();
    public DbSet<ProductImageEntity> ProductImages => Set<ProductImageEntity>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<CustomerAddress> Addresses => Set<CustomerAddress>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusEvent> OrderStatusEvents => Set<OrderStatusEvent>();
    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AdminAuditEntry> AuditLog => Set<AdminAuditEntry>();
    public DbSet<StoreSetting> Settings => Set<StoreSetting>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<CategoryEntity>(e =>
        {
            e.ToTable("Categories");
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Slug).HasMaxLength(200);
            e.HasIndex(x => x.Slug).IsUnique();
        });

        builder.Entity<ProductEntity>(e =>
        {
            e.ToTable("Products");
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Name).HasMaxLength(300);
            e.Property(x => x.Slug).HasMaxLength(300);
            e.Property(x => x.Sku).HasMaxLength(100);
            e.Property(x => x.RegularPrice).HasPrecision(12, 3); // JOD has 3 decimal places (fils)
            e.Property(x => x.SalePrice).HasPrecision(12, 3);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.Sku);
            e.HasIndex(x => new { x.IsPublished, x.SortOrder });
            e.Ignore(x => x.EffectivePrice);
            e.Ignore(x => x.OnSale);
            e.HasMany(x => x.Images).WithOne().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProductImageEntity>(e =>
        {
            e.ToTable("ProductImages");
            e.Property(x => x.Url).HasMaxLength(1000);
            e.Property(x => x.ThumbnailUrl).HasMaxLength(1000);
            e.Property(x => x.Alt).HasMaxLength(300);
        });

        builder.Entity<AppUser>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(150);
            e.HasMany(x => x.Addresses).WithOne().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CustomerAddress>(e =>
        {
            e.ToTable("CustomerAddresses");
            e.Property(x => x.Label).HasMaxLength(50);
            e.Property(x => x.RecipientName).HasMaxLength(150);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Governorate).HasMaxLength(50);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.Street).HasMaxLength(200);
            e.Property(x => x.Building).HasMaxLength(100);
            e.Property(x => x.Details).HasMaxLength(500);
            e.HasIndex(x => x.UserId);
        });

        builder.Entity<Cart>(e =>
        {
            e.ToTable("Carts");
            e.Property(x => x.CouponCode).HasMaxLength(50);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.UpdatedAt);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.CartId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CartItem>(e =>
        {
            e.ToTable("CartItems");
            e.HasIndex(x => new { x.CartId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Coupon>(e =>
        {
            e.ToTable("Coupons");
            e.Property(x => x.Code).HasMaxLength(50);
            e.Property(x => x.Description).HasMaxLength(300);
            e.Property(x => x.Amount).HasPrecision(12, 3);
            e.Property(x => x.MinimumSubtotal).HasPrecision(12, 3);
            e.HasIndex(x => x.Code).IsUnique();
        });

        builder.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.Property(x => x.Number).HasMaxLength(20);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.Property(x => x.CustomerName).HasMaxLength(150);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Governorate).HasMaxLength(50);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.Street).HasMaxLength(200);
            e.Property(x => x.Building).HasMaxLength(100);
            e.Property(x => x.AddressDetails).HasMaxLength(500);
            e.Property(x => x.CustomerNote).HasMaxLength(1000);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.CouponCode).HasMaxLength(50);
            e.Property(x => x.StaffNote).HasMaxLength(2000);
            foreach (var p in new[] { nameof(Order.Subtotal), nameof(Order.Discount), nameof(Order.ShippingFee), nameof(Order.Total) })
                e.Property(p).HasPrecision(12, 3);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.History).WithOne().HasForeignKey(h => h.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<OrderItem>(e =>
        {
            e.ToTable("OrderItems");
            e.Property(x => x.ProductName).HasMaxLength(300);
            e.Property(x => x.Sku).HasMaxLength(100);
            e.Property(x => x.ImageUrl).HasMaxLength(1000);
            e.Property(x => x.UnitPrice).HasPrecision(12, 3);
            e.Property(x => x.LineTotal).HasPrecision(12, 3);
            e.HasIndex(x => x.ProductId);
        });

        builder.Entity<OrderStatusEvent>(e =>
        {
            e.ToTable("OrderStatusEvents");
            e.Property(x => x.Note).HasMaxLength(500);
        });

        builder.Entity<WishlistItem>(e =>
        {
            e.ToTable("WishlistItems");
            e.HasIndex(x => new { x.UserId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Notification>(e =>
        {
            e.ToTable("Notifications");
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(1000);
            e.Property(x => x.Url).HasMaxLength(300);
            e.HasIndex(x => new { x.UserId, x.ReadAt });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AdminAuditEntry>(e =>
        {
            e.ToTable("AdminAuditLog");
            e.Property(x => x.UserEmail).HasMaxLength(256);
            e.Property(x => x.Action).HasMaxLength(100);
            e.Property(x => x.EntityType).HasMaxLength(50);
            e.Property(x => x.EntityId).HasMaxLength(100);
            e.Property(x => x.Details).HasMaxLength(2000);
            e.HasIndex(x => x.CreatedAt);
        });

        builder.Entity<StoreSetting>(e =>
        {
            e.ToTable("StoreSettings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
        });

        builder.Entity<ProductCategory>(e =>
        {
            e.ToTable("ProductCategories");
            e.HasKey(x => new { x.ProductId, x.CategoryId });
            e.HasOne(x => x.Product).WithMany(p => p.Categories).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Category).WithMany(c => c.Products).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
