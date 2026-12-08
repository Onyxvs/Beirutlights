using System.Text.Json;
using BeirutLights.Web.Data;
using BeirutLights.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

/// <summary>A page whose copy is edited in the admin; <see cref="Normalize"/> repairs stored data (fixed slots, nulls).</summary>
public interface IEditablePage
{
    void Normalize();
}

/// <summary>The About page (/about-us/). Defaults are the original copy from beirutlights.com.</summary>
public sealed class AboutPageContent : IEditablePage
{
    public const string Key = "page:about";

    public string Eyebrow { get; set; } = "عن الشركة";
    public string Title { get; set; } = "الارتقاء بمستوى الراحة اليومية مع المناديل الورقية الفاخرة";
    /// <summary>Paragraphs separated by an empty line; the first one is shown larger.</summary>
    public string Body { get; set; } = """
        في شركة أضواء بيروت لصناعة منتجات الورق الصحي نحرص على تقديم مناديل ورقية عالية الجودة، بنعومة فائقة وامتصاص فعّال يمنحكم راحة حقيقية في الاستخدام اليومي، مع سرعة في تجهيز وتسليم الطلبات.

        نوفّر مجموعة من المنتجات مثل: ماستر، فيروز، مونتروزا، مسايا، العراقة وغيرها، لتلبية مختلف احتياجاتكم بثقة.

        نستمر في أضواء بيروت بتقديم منتجات موثوقة تجمع بين الجودة والقيمة في كل استخدام.
        """;
    public bool ShowMissionVision { get; set; } = true;
    public TitledText Mission { get; set; } = new()
    {
        Title = "رسالتنا",
        Text = "توفير تجربة راقية في الضروريات اليومية من خلال تقديم مناديل ورقية فاخرة عالية الجودة تجمع بين الجودة والنعومة والأناقة. نهدف إلى جلب الراحة والرقي إلى حياة عملائنا، وتعزيز كل لحظة بلمسة من الفخامة من منتجات شركة أضواء بيروت."
    };
    public TitledText Vision { get; set; } = new()
    {
        Title = "رؤيتنا",
        Text = "أن نكون العلامة التجارية الرائدة في مناديل الورق الفاخرة، والمعروفة بالجودة التي لا مثيل لها والرقي والاستدامة، وتحويل الطريقة التي ينظر بها الناس إلى المنتجات اليومية. رؤيتنا هي وضع معايير جديدة للراحة والأناقة، لتصبح اسمًا مألوفًا مرادفًا للأناقة والتميز."
    };
    public bool ShowSpecialties { get; set; } = true;
    public string SpecialtiesTitle { get; set; } = "منتجات الورق الصحي هي تخصصنا";
    /// <summary>Four specialty cards (each keeps its icon); a blank title hides the card.</summary>
    public List<PillarContent> Pillars { get; set; } =
    [
        new() { Title = "مناشف ورقية للمطبخ", Text = "إن وجود هذه اللفائف الورقية في المطبخ أو في أي مكان آخر في المنزل يجعل من السهل عليك القيام بالعمل الذي يتطلب أيدي وأدوات جافة ونظيفة.", LinkLabel = "رول مطبخ", LinkUrl = SiteUrls.Category("رول-مطبخ") },
        new() { Title = "مناديل فاخرة", Text = "ننتج مناديل الوجه بأحجام مختلفة، في عبوات بلاستيكية وكرتونية، وبتصاميم مختلفة.", LinkLabel = "مناديل وجه", LinkUrl = SiteUrls.Category("مناديل-وجه") },
        new() { Title = "رول الحمام", Text = "المتانة والقدرة على الامتصاص العالي هي المواصفات التي تميز ورق التواليت الجيد، وهذا ما نقدمه في منتجاتنا، بالإضافة إلى قدرة المناديل على الذوبان في الماء بعد الاستخدام.", LinkLabel = "تواليت رول", LinkUrl = SiteUrls.Category("تواليت-رول") },
        new() { Title = "ورق صحي فاخر", Text = "نحن ننتج أنواعًا مختلفة من مناديل المطاعم، مثل مناديل التجفيف المقطوعة تلقائيًا، ومناديل الطي، ومناديل المائدة، وغيرها، بمواصفات عالية.", LinkLabel = "تواصل معنا", LinkUrl = SiteUrls.Contact }
    ];
    public bool ShowCta { get; set; } = true;
    public string CtaTitle { get; set; } = "شركة رائدة وذات خبرة في مجال إنتاج المناديل الورقية الفاخرة والحديثة";
    public string CtaLabel { get; set; } = "اتصل بنا الآن";
    public string CtaUrl { get; set; } = SiteUrls.Contact;

    public static IReadOnlyList<string> Paragraphs(string? text) =>
        System.Text.RegularExpressions.Regex.Split((text ?? "").Replace("\r", ""), @"\n\s*\n")
            .Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    public void Normalize()
    {
        var d = new AboutPageContent();
        Mission ??= d.Mission;
        Vision ??= d.Vision;
        Pillars = [.. (Pillars ?? []).Take(4).Select(p => p ?? new PillarContent())];
        while (Pillars.Count < 4) Pillars.Add(new PillarContent());
    }
}

public sealed class PillarContent
{
    public string Title { get; set; } = "";
    public string? Text { get; set; }
    /// <summary>Optional link under the card; blank label = no link.</summary>
    public string? LinkLabel { get; set; }
    public string? LinkUrl { get; set; }
}

/// <summary>The Contact page (/contact/) headings. The phone, emails, address and links are <see cref="StoreContactDetails"/>.</summary>
public sealed class ContactPageContent : IEditablePage
{
    public const string Key = "page:contact";

    public string Eyebrow { get; set; } = "للمبيعات والدعم";
    public string Title { get; set; } = "تواصل معنا";
    public string? Lead { get; set; } = "يمكنكم التواصل معنا في أي وقت عبر قنواتنا المختلفة، حيث نوفر دعمًا متواصلًا وخدمة عملاء مميزة لتلبية جميع استفساراتكم واحتياجاتكم.";
    public string PhoneTitle { get; set; } = "اتصل بنا";
    public string EmailTitle { get; set; } = "راسلنا بالبريد الإلكتروني";
    public string LocationTitle { get; set; } = "موقعنا";
    public string MapLinkLabel { get; set; } = "افتح في الخريطة";
    public bool ShowSocial { get; set; } = true;
    public string SocialTitle { get; set; } = "تابعونا";

    /// <summary>Card headings left blank fall back to the original wording (a card always needs a heading).</summary>
    public void Normalize()
    {
        var d = new ContactPageContent();
        if (string.IsNullOrWhiteSpace(PhoneTitle)) PhoneTitle = d.PhoneTitle;
        if (string.IsNullOrWhiteSpace(EmailTitle)) EmailTitle = d.EmailTitle;
        if (string.IsNullOrWhiteSpace(LocationTitle)) LocationTitle = d.LocationTitle;
        if (string.IsNullOrWhiteSpace(MapLinkLabel)) MapLinkLabel = d.MapLinkLabel;
        if (string.IsNullOrWhiteSpace(SocialTitle)) SocialTitle = d.SocialTitle;
    }
}

public sealed class NavLink
{
    public string Label { get; set; } = "";
    public string Url { get; set; } = "";

    public NavLink() { }
    public NavLink(string label, string url) { Label = label; Url = url; }
}

public sealed class LinkColumn
{
    public string Title { get; set; } = "";
    public List<NavLink> Links { get; set; } = [];
}

/// <summary>
/// The header menu and the footer (text, two link columns, contact heading, copyright), shown on every page.
/// Defaults are the original menu and footer.
/// </summary>
public sealed class SiteChromeContent : IEditablePage
{
    public const string Key = "page:chrome";
    public const int MaxLinks = 8;

    public List<NavLink> HeaderLinks { get; set; } =
    [
        new("الرئيسية", "/"),
        new("المتجر", SiteUrls.Shop),
        new("العروض", SiteUrls.Category("عروض")),
        new("علامتك الخاصة", "/#private-label"),
        new("من نحن", SiteUrls.About),
        new("اتصل بنا", SiteUrls.Contact)
    ];

    public string FooterText { get; set; } = "شركة أضواء بيروت لصناعة المناديل الورقية الفاخرة — خبرة تمتد لأكثر من ٢٠ عامًا في تصنيع منتجات ورقية صحية عالية الجودة.";
    public LinkColumn FooterColumn1 { get; set; } = new()
    {
        Title = "الأصناف",
        Links =
        [
            new("مناديل وجه", SiteUrls.Category("مناديل-وجه")),
            new("رول مطبخ", SiteUrls.Category("رول-مطبخ")),
            new("تواليت رول", SiteUrls.Category("تواليت-رول")),
            new("عروض", SiteUrls.Category("عروض"))
        ]
    };
    public LinkColumn FooterColumn2 { get; set; } = new()
    {
        Title = "روابط مفيدة",
        Links =
        [
            new("الرئيسية", "/"),
            new("من نحن", SiteUrls.About),
            new("المتجر", SiteUrls.Shop),
            new("تواصل معنا", SiteUrls.Contact),
            new("حسابي", "/account/"),
            new("قائمة الرغبات", "/account/wishlist/"),
            new("سلة المشتريات", "/cart/")
        ]
    };
    public string ContactTitle { get; set; } = "تواصل";
    public bool ShowFooterSearch { get; set; } = true;
    /// <summary>{year} is replaced with the current year.</summary>
    public string Copyright { get; set; } = "حقوق النشر © {year} شركة أضواء بيروت لصناعة المناديل الورقية الفاخرة. جميع الحقوق محفوظة.";

    public string CopyrightText => (Copyright ?? "").Replace("{year}", StoreTime.Now.Year.ToString());

    /// <summary>
    /// The header link for the current page: the longest link path that the page's path starts with
    /// ("/" only on the homepage); product and category pages fall back to the shop link.
    /// </summary>
    public NavLink? ActiveHeaderLink(string path)
    {
        static string PathOf(string url) => Uri.UnescapeDataString(url.Split('#', '?')[0]).TrimEnd('/') + "/";
        var candidates = HeaderLinks.Where(l => l.Url.StartsWith('/') && !l.Url.Contains('#')).ToList();
        var best = candidates
            .Where(l => PathOf(l.Url) is var p && (p == "/" ? path == "/" : path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(l => PathOf(l.Url).Length)
            .FirstOrDefault();
        if (best is null && (path.StartsWith("/product/") || path.StartsWith("/product-category/")))
            best = candidates.FirstOrDefault(l => PathOf(l.Url) == SiteUrls.Shop);
        return best;
    }

    public void Normalize()
    {
        var d = new SiteChromeContent();
        HeaderLinks = Clean(HeaderLinks);
        if (HeaderLinks.Count == 0) HeaderLinks = d.HeaderLinks; // the menu is never empty
        FooterColumn1 ??= d.FooterColumn1;
        FooterColumn2 ??= d.FooterColumn2;
        FooterColumn1.Links = Clean(FooterColumn1.Links);
        FooterColumn2.Links = Clean(FooterColumn2.Links);
        if (string.IsNullOrWhiteSpace(ContactTitle)) ContactTitle = d.ContactTitle;
    }

    /// <summary>Drops blank rows (an empty label removes a link) and keeps at most <see cref="MaxLinks"/>.</summary>
    private static List<NavLink> Clean(List<NavLink>? links) =>
        [.. (links ?? []).Where(l => l is not null && !string.IsNullOrWhiteSpace(l.Label) && !string.IsNullOrWhiteSpace(l.Url))
            .Select(l => new NavLink(l.Label.Trim(), l.Url.Trim())).Take(MaxLinks)];
}

/// <summary>
/// The shop page (/shop/ and the category pages): headings, an optional notice above the products and the no-results box.
/// Category pages show the category's own description (edited with the category) and fall back to <see cref="Lead"/>.
/// </summary>
public sealed class ShopPageContent : IEditablePage
{
    public const string Key = "page:shop";

    public string Title { get; set; } = "المنتجات";
    public string? Lead { get; set; } = "مناديل فائقة الجودة وناعمة للغاية للرفاهية اليومية";
    public string? MetaDescription { get; set; } = "تسوّق مناديل الوجه، رول المطبخ والتواليت رول من أضواء بيروت: ماستر، فيروز، مونتروزا، مسايا، العراقة وفريز.";
    public string AllLabel { get; set; } = "الكل";
    public bool ShowSearch { get; set; } = true;
    /// <summary>A short notice above the products (offers, delivery…); blank = hidden.</summary>
    public string? NoticeText { get; set; }
    public string? NoticeLinkLabel { get; set; }
    public string? NoticeLinkUrl { get; set; }
    public string EmptyTitle { get; set; } = "لا توجد منتجات مطابقة";
    public string? EmptyText { get; set; } = "جرّب كلمة بحث أخرى أو تصفّح كل المنتجات.";
    public string EmptyButtonLabel { get; set; } = "كل المنتجات";

    public void Normalize()
    {
        var d = new ShopPageContent();
        if (string.IsNullOrWhiteSpace(Title)) Title = d.Title;
        if (string.IsNullOrWhiteSpace(AllLabel)) AllLabel = d.AllLabel;
        if (string.IsNullOrWhiteSpace(EmptyTitle)) EmptyTitle = d.EmptyTitle;
        if (string.IsNullOrWhiteSpace(EmptyButtonLabel)) EmptyButtonLabel = d.EmptyButtonLabel;
    }
}

/// <summary>
/// The wording shared by every product page (/product/…): stock labels, the cart button and note, up to three
/// highlights under the button, and the description and related-products sections. Each product's own name, price,
/// images and description are edited with the product.
/// </summary>
public sealed class ProductPageContent : IEditablePage
{
    public const string Key = "page:product";
    public const int MaxRelated = 8;

    public string InStockLabel { get; set; } = "متوفر في المخزون";
    public string OutOfStockLabel { get; set; } = "غير متوفر حاليًا";
    public string AddToCartLabel { get; set; } = "إضافة إلى السلة";
    public string? BuyNote { get; set; } = "ستنتقل إلى سلة المشتريات لإتمام الطلب والدفع بأمان عبر متجرنا.";
    /// <summary>Three short points under the cart button (each keeps its icon); a blank title hides it.</summary>
    public List<TitledText> Highlights { get; set; } = [new(), new(), new()];
    public bool ShowInquiry { get; set; } = true;
    public string InquiryLabel { get; set; } = "للاستفسار";
    public string DescriptionTitle { get; set; } = "الوصف";
    public bool ShowRelated { get; set; } = true;
    public string RelatedTitle { get; set; } = "منتجات ذات صلة";
    public int RelatedCount { get; set; } = 4;

    public void Normalize()
    {
        var d = new ProductPageContent();
        if (string.IsNullOrWhiteSpace(InStockLabel)) InStockLabel = d.InStockLabel;
        if (string.IsNullOrWhiteSpace(OutOfStockLabel)) OutOfStockLabel = d.OutOfStockLabel;
        if (string.IsNullOrWhiteSpace(AddToCartLabel)) AddToCartLabel = d.AddToCartLabel;
        if (string.IsNullOrWhiteSpace(InquiryLabel)) InquiryLabel = d.InquiryLabel;
        if (string.IsNullOrWhiteSpace(DescriptionTitle)) DescriptionTitle = d.DescriptionTitle;
        if (string.IsNullOrWhiteSpace(RelatedTitle)) RelatedTitle = d.RelatedTitle;
        RelatedCount = Math.Clamp(RelatedCount, 1, MaxRelated);
        Highlights = [.. (Highlights ?? []).Take(3).Select(h => h ?? new TitledText())];
        while (Highlights.Count < 3) Highlights.Add(new TitledText());
    }
}

/// <summary>The cart page (/cart/): headings, button texts, the empty-cart box and an optional note in the summary.</summary>
public sealed class CartPageContent : IEditablePage
{
    public const string Key = "page:cart";

    public string Title { get; set; } = "سلة المشتريات";
    public string EmptyTitle { get; set; } = "سلتك فارغة";
    public string? EmptyText { get; set; } = "تصفّح مناديلنا الفاخرة وأضف ما يناسبك.";
    public string EmptyButtonLabel { get; set; } = "تسوّق الآن";
    public string ContinueLabel { get; set; } = "متابعة التسوق";
    public string SummaryTitle { get; set; } = "ملخص الطلب";
    public bool ShowCoupon { get; set; } = true;
    public string CheckoutLabel { get; set; } = "إتمام الطلب";
    /// <summary>A short note under the checkout button (delivery times, minimum order…); blank = hidden.</summary>
    public string? Note { get; set; }

    public void Normalize()
    {
        var d = new CartPageContent();
        if (string.IsNullOrWhiteSpace(Title)) Title = d.Title;
        if (string.IsNullOrWhiteSpace(EmptyTitle)) EmptyTitle = d.EmptyTitle;
        if (string.IsNullOrWhiteSpace(EmptyButtonLabel)) EmptyButtonLabel = d.EmptyButtonLabel;
        if (string.IsNullOrWhiteSpace(ContinueLabel)) ContinueLabel = d.ContinueLabel;
        if (string.IsNullOrWhiteSpace(SummaryTitle)) SummaryTitle = d.SummaryTitle;
        if (string.IsNullOrWhiteSpace(CheckoutLabel)) CheckoutLabel = d.CheckoutLabel;
    }
}

/// <summary>
/// The checkout page (/checkout/) and the thank-you message after an order is placed. Form field names and error
/// messages stay fixed; the order number, phone and totals are always filled in automatically.
/// </summary>
public sealed class CheckoutPageContent : IEditablePage
{
    public const string Key = "page:checkout";

    public string Title { get; set; } = "إتمام الطلب";
    public string ContactTitle { get; set; } = "بيانات التواصل";
    public string AddressTitle { get; set; } = "عنوان التوصيل";
    public string PaymentTitle { get; set; } = "طريقة الدفع";
    public string CodTitle { get; set; } = "الدفع عند الاستلام";
    public string? CodText { get; set; } = "ادفع نقدًا عند وصول طلبك.";
    public string NotePlaceholder { get; set; } = "مثل: أفضل وقت للتوصيل";
    public string PlaceLabel { get; set; } = "تأكيد الطلب";
    public string? PlaceNote { get; set; } = "بالضغط على «تأكيد الطلب» يُرسل طلبك وتدفع عند الاستلام. سنتواصل معك لتأكيد موعد التوصيل.";
    public string ThanksTitle { get; set; } = "شكرًا لك! تم استلام طلبك";
    /// <summary>An extra line under the order number on the thank-you page; blank = none.</summary>
    public string? ThanksText { get; set; }

    public void Normalize()
    {
        var d = new CheckoutPageContent();
        if (string.IsNullOrWhiteSpace(Title)) Title = d.Title;
        if (string.IsNullOrWhiteSpace(ContactTitle)) ContactTitle = d.ContactTitle;
        if (string.IsNullOrWhiteSpace(AddressTitle)) AddressTitle = d.AddressTitle;
        if (string.IsNullOrWhiteSpace(PaymentTitle)) PaymentTitle = d.PaymentTitle;
        if (string.IsNullOrWhiteSpace(CodTitle)) CodTitle = d.CodTitle;
        if (string.IsNullOrWhiteSpace(NotePlaceholder)) NotePlaceholder = d.NotePlaceholder;
        if (string.IsNullOrWhiteSpace(PlaceLabel)) PlaceLabel = d.PlaceLabel;
        if (string.IsNullOrWhiteSpace(ThanksTitle)) ThanksTitle = d.ThanksTitle;
    }
}

/// <summary>
/// The customer account pages: sign-in and sign-up headings, the account overview (greeting, button, an optional
/// notice), the empty "my orders" / "my addresses" boxes and the wishlist page. Form fields and messages stay fixed.
/// </summary>
public sealed class AccountPageContent : IEditablePage
{
    public const string Key = "page:account";

    public string LoginTitle { get; set; } = "تسجيل الدخول";
    public string? LoginLead { get; set; } = "أهلًا بعودتك إلى أضواء بيروت.";
    public string RegisterTitle { get; set; } = "إنشاء حساب";
    public string? RegisterLead { get; set; } = "احفظ عناوينك وتابع طلباتك بسهولة.";
    /// <summary>Shown before the customer's first name, e.g. "أهلًا أحمد".</summary>
    public string Greeting { get; set; } = "أهلًا";
    public string ShopButtonLabel { get; set; } = "تسوّق الآن";
    /// <summary>A note at the top of the account overview (offers, news); blank = hidden.</summary>
    public string? Notice { get; set; }
    public string? OrdersEmptyText { get; set; } = "لم تطلب أي شيء بعد. ستظهر طلباتك هنا مع حالة كل طلب.";
    public string? AddressesEmptyText { get; set; } = "لا توجد عناوين محفوظة. أضف عنوان التوصيل ليكون جاهزًا عند الطلب.";
    public string WishlistTitle { get; set; } = "المفضلة";
    public string? WishlistEmptyText { get; set; } = "لا توجد منتجات في المفضلة. اضغط على القلب في أي منتج لحفظه هنا.";
    public string WishlistButtonLabel { get; set; } = "تصفّح المنتجات";

    public void Normalize()
    {
        var d = new AccountPageContent();
        if (string.IsNullOrWhiteSpace(LoginTitle)) LoginTitle = d.LoginTitle;
        if (string.IsNullOrWhiteSpace(RegisterTitle)) RegisterTitle = d.RegisterTitle;
        if (string.IsNullOrWhiteSpace(Greeting)) Greeting = d.Greeting;
        if (string.IsNullOrWhiteSpace(ShopButtonLabel)) ShopButtonLabel = d.ShopButtonLabel;
        if (string.IsNullOrWhiteSpace(WishlistTitle)) WishlistTitle = d.WishlistTitle;
        if (string.IsNullOrWhiteSpace(WishlistButtonLabel)) WishlistButtonLabel = d.WishlistButtonLabel;
    }
}

/// <summary>
/// The store's phone, emails, address, map and social links. Edited by admins on the contact-page editor and layered
/// over the Brand section of appsettings.json, so the header, footer, homepage, contact page and emails all follow.
/// </summary>
public sealed class StoreContactDetails : IEditablePage
{
    public const string Key = "brand";

    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string? SecondaryEmail { get; set; }
    public string AddressAr { get; set; } = "";
    public string? MapUrl { get; set; }
    public string? FacebookUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? XUrl { get; set; }

    public static StoreContactDetails From(BrandOptions b) => new()
    {
        Phone = b.Phone, Email = b.Email, SecondaryEmail = b.SecondaryEmail, AddressAr = b.AddressAr, MapUrl = b.MapUrl,
        FacebookUrl = b.FacebookUrl, InstagramUrl = b.InstagramUrl, XUrl = b.XUrl
    };

    public void ApplyTo(BrandOptions b)
    {
        b.Phone = Phone;
        b.Email = Email;
        b.SecondaryEmail = SecondaryEmail;
        b.AddressAr = AddressAr;
        b.MapUrl = MapUrl;
        b.FacebookUrl = FacebookUrl;
        b.InstagramUrl = InstagramUrl;
        b.XUrl = XUrl;
    }

    public void Normalize() { }
}

/// <summary>Loads and saves edited pages as JSON rows in StoreSettings (cached; a save applies from the next request).</summary>
public sealed class PageContentStore(IServiceScopeFactory scopes, IMemoryCache cache)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static string CacheKey(string key) => "settings:" + key;

    /// <summary>The stored page, or null when it has never been edited.</summary>
    public T? Find<T>(string key) where T : class, IEditablePage => cache.GetOrCreate(CacheKey(key), entry =>
    {
        entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
        using var scope = scopes.CreateScope();
        var row = scope.ServiceProvider.GetRequiredService<StoreDbContext>().Settings.AsNoTracking().FirstOrDefault(s => s.Key == key);
        if (row is null) return null;
        try
        {
            var value = JsonSerializer.Deserialize<T>(row.Value, Json);
            value?.Normalize();
            return value;
        }
        catch (JsonException) { return null; }
    });

    public T Load<T>(string key) where T : class, IEditablePage, new()
    {
        if (Find<T>(key) is { } stored) return stored;
        var fresh = new T();
        fresh.Normalize();
        return fresh;
    }

    public async Task SaveAsync<T>(StoreDbContext db, string key, T content, CancellationToken ct = default) where T : class, IEditablePage
    {
        content.Normalize();
        var value = JsonSerializer.Serialize(content, Json);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is null) db.Settings.Add(new StoreSetting { Key = key, Value = value });
        else
        {
            row.Value = value;
            row.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        cache.Remove(CacheKey(key));
    }

    public async Task ResetAsync(StoreDbContext db, string key, CancellationToken ct = default)
    {
        await db.Settings.Where(s => s.Key == key).ExecuteDeleteAsync(ct);
        cache.Remove(CacheKey(key));
    }
}

/// <summary>Applies the admin-edited contact details on top of the configured <see cref="BrandOptions"/>.</summary>
public sealed class BrandSettingsPostConfigure(PageContentStore store) : IPostConfigureOptions<BrandOptions>
{
    public void PostConfigure(string? name, BrandOptions options)
    {
        try
        {
            store.Find<StoreContactDetails>(StoreContactDetails.Key)?.ApplyTo(options);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or Npgsql.PostgresException or InvalidOperationException)
        {
            // Database not migrated yet (first start): configured values apply.
        }
    }
}
