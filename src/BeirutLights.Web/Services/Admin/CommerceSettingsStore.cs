using System.Text.Json;
using BeirutLights.Web.Data;
using BeirutLights.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services.Admin;

/// <summary>The commerce settings the owner edits in the admin (everything else stays in appsettings.json).</summary>
public sealed class EditableCommerceSettings
{
    public int MaxQuantityPerLine { get; set; } = 50;
    public ShippingOptions Shipping { get; set; } = new();
    public CheckoutOptions Checkout { get; set; } = new();

    public static EditableCommerceSettings From(CommerceOptions o) => new()
    {
        MaxQuantityPerLine = o.MaxQuantityPerLine,
        Shipping = new ShippingOptions
        {
            IsEstimate = o.Shipping.IsEstimate,
            DefaultFee = o.Shipping.DefaultFee,
            Fees = new Dictionary<string, decimal>(o.Shipping.Fees),
            FreeShippingThreshold = o.Shipping.FreeShippingThreshold
        },
        Checkout = new CheckoutOptions
        {
            AllowGuestCheckout = o.Checkout.AllowGuestCheckout,
            DeliveryGovernorates = [.. o.Checkout.DeliveryGovernorates],
            CashOnDelivery = o.Checkout.CashOnDelivery,
            NotifyEmail = o.Checkout.NotifyEmail
        }
    };

    public void ApplyTo(CommerceOptions o)
    {
        o.MaxQuantityPerLine = MaxQuantityPerLine;
        o.Shipping = Shipping;
        o.Checkout = Checkout;
    }
}

/// <summary>
/// Stores the admin-edited commerce settings in the database and layers them over appsettings.json.
/// Consumers read <see cref="IOptionsSnapshot{CommerceOptions}"/>, so a saved change applies from the next request.
/// </summary>
public sealed class CommerceSettingsStore(IServiceScopeFactory scopes, IMemoryCache cache)
{
    public const string Key = "commerce";
    private const string CacheKey = "settings:commerce";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public EditableCommerceSettings? Load()
    {
        return cache.GetOrCreate(CacheKey, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            using var scope = scopes.CreateScope();
            var row = scope.ServiceProvider.GetRequiredService<StoreDbContext>().Settings.AsNoTracking().FirstOrDefault(s => s.Key == Key);
            return row is null ? null : JsonSerializer.Deserialize<EditableCommerceSettings>(row.Value, Json);
        });
    }

    public async Task SaveAsync(StoreDbContext db, EditableCommerceSettings settings, CancellationToken ct = default)
    {
        var value = JsonSerializer.Serialize(settings, Json);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, ct);
        if (row is null) db.Settings.Add(new StoreSetting { Key = Key, Value = value });
        else
        {
            row.Value = value;
            row.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        cache.Remove(CacheKey);
    }
}

/// <summary>Applies the stored settings on top of the configured <see cref="CommerceOptions"/>.</summary>
public sealed class CommerceSettingsPostConfigure(CommerceSettingsStore store) : IPostConfigureOptions<CommerceOptions>
{
    public void PostConfigure(string? name, CommerceOptions options)
    {
        try
        {
            store.Load()?.ApplyTo(options);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or Npgsql.PostgresException or InvalidOperationException)
        {
            // Database not migrated yet (first start): configured values apply.
        }
    }
}
