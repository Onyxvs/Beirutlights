namespace BeirutLights.Web.Options;

/// <summary>Company facts as published on beirutlights.com (header, contact and about pages).</summary>
public sealed class BrandOptions
{
    public const string SectionName = "Brand";

    public string NameAr { get; set; } = "أضواء بيروت";
    public string NameEn { get; set; } = "Beirut Lights";
    public string LegalNameAr { get; set; } = "شركة أضواء بيروت لصناعة المناديل الورقية الفاخرة";
    public string TaglineEn { get; set; } = "Luxurious Paper Tissues";
    public string SiteUrl { get; set; } = "https://beirutlights.com";

    public string Phone { get; set; } = "+962 7 9773 3665";
    public string Email { get; set; } = "info@beirutlights.com";
    /// <summary>Second address listed on the live contact page.</summary>
    public string? SecondaryEmail { get; set; }
    public string AddressAr { get; set; } = "";
    public string? MapUrl { get; set; }

    public string? FacebookUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? XUrl { get; set; }

    public string PhoneHref => "tel:" + new string(Phone.Where(c => char.IsDigit(c) || c == '+').ToArray());

    /// <summary>WhatsApp chat link for the same number (wa.me takes digits only, no "+").</summary>
    public string WhatsAppUrl => "https://wa.me/" + new string(Phone.Where(char.IsDigit).ToArray());
}
