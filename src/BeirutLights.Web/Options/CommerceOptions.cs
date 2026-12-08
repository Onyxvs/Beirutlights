namespace BeirutLights.Web.Options;

/// <summary>Store-wide commerce settings: currency formatting, cart rules and delivery fees.</summary>
public sealed class CommerceOptions
{
    public const string SectionName = "Commerce";

    public string Currency { get; set; } = "JOD";
    /// <summary>Written before the amount, as on the WooCommerce store ("د.ا 7.00").</summary>
    public string PricePrefix { get; set; } = "د.ا ";
    public string PriceSuffix { get; set; } = "";

    /// <summary>
    /// Add-to-cart goes to the store's own cart instead of WooCommerce. Keep off in Production until the native
    /// checkout (platform phase 4) is live, otherwise customers could fill a cart they can't check out.
    /// </summary>
    public bool NativeCart { get; set; }

    /// <summary>Highest quantity of one product per cart (wholesale orders go through the contact form).</summary>
    public int MaxQuantityPerLine { get; set; } = 50;

    public ShippingOptions Shipping { get; set; } = new();
    public CheckoutOptions Checkout { get; set; } = new();
}

public sealed class CheckoutOptions
{
    /// <summary>Guests can order with name, email and phone; they get a private link to the order.</summary>
    public bool AllowGuestCheckout { get; set; } = true;
    /// <summary>Governorates the store delivers to. Empty = all of <see cref="Services.Jordan.Governorates"/>.</summary>
    public List<string> DeliveryGovernorates { get; set; } = [];
    public bool CashOnDelivery { get; set; } = true;
    /// <summary>Copy of every new order goes here (when email is configured).</summary>
    public string? NotifyEmail { get; set; }

    public IReadOnlyList<string> EffectiveGovernorates =>
        DeliveryGovernorates.Count == 0 ? Services.Jordan.Governorates : DeliveryGovernorates;
}

public sealed class ShippingOptions
{
    /// <summary>True while the fees below are placeholders: the cart then labels delivery as an estimate.</summary>
    public bool IsEstimate { get; set; } = true;
    /// <summary>Fee for a governorate not listed in <see cref="Fees"/>.</summary>
    public decimal DefaultFee { get; set; } = 3.00m;
    /// <summary>Delivery fee per governorate (names as in <see cref="Services.Jordan.Governorates"/>).</summary>
    public Dictionary<string, decimal> Fees { get; set; } = new();
    /// <summary>Subtotal (after discount) from which delivery is free; null = never free.</summary>
    public decimal? FreeShippingThreshold { get; set; }

    public decimal FeeFor(string governorate) => Fees.TryGetValue(governorate, out var fee) ? fee : DefaultFee;
}
