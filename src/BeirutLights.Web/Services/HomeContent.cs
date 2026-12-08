using System.Text.Json;
using BeirutLights.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BeirutLights.Web.Services;

/// <summary>
/// Everything on the homepage that the owner edits in the admin (/admin/homepage/): texts, images, which products
/// appear, and which sections are shown. Stored as one JSON row in the StoreSettings table. Every value starts as the
/// site's original copy, so an empty database renders exactly the homepage as designed. Text is always HTML-encoded
/// when rendered; a line break in a title becomes a line break on the page.
/// </summary>
public sealed class HomeContent
{
    public HeroContent Hero { get; set; } = new();
    public SectionText Categories { get; set; } = new() { Title = "تسوّق حسب الأصناف", Subtitle = "مناديل فائقة الجودة وناعمة للغاية للرفاهية اليومية" };
    public BannerContent Offer { get; set; } = new();
    public ProductSection Bundles { get; set; } = new() { Title = "باقات التوفير", Subtitle = "باقات مختارة توفر عليك أكثر — مثالية للبيت والمكتب" };
    public ProductSection Products { get; set; } = new() { Title = "جميع المنتجات", Subtitle = "من مناديل الوجه إلى رول المطبخ والتواليت — جودة واحدة في كل صنف" };
    public PrivateLabelContent PrivateLabel { get; set; } = new();
    public AboutContent About { get; set; } = new();
    public WhyContent Why { get; set; } = new();
    public SectionText Rooms { get; set; } = new() { Title = "في كل ركن من بيتك" };
    public ReviewsContent Reviews { get; set; } = new();
    public SectionText Contact { get; set; } = new() { Title = "ابقَ على تواصل معنا", Subtitle = "للطلبات، عروض الجملة أو خدمة العلامة التجارية الخاصة — فريقنا جاهز لخدمتك." };

    /// <summary>Title text with line breaks, split for rendering (each line is encoded separately).</summary>
    public static IReadOnlyList<string> Lines(string? text) =>
        (text ?? "").Replace("\r", "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Only site paths, page anchors and https links are allowed as button targets.</summary>
    public static bool IsSafeLink(string? url) =>
        !string.IsNullOrWhiteSpace(url) && (
            (url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\")) ||
            url.StartsWith('#') ||
            (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "https" or "http"));
}

public class SectionText
{
    public bool Show { get; set; } = true;
    public string Title { get; set; } = "";
    public string? Subtitle { get; set; }
}

public sealed class ProductSection : SectionText
{
    /// <summary>Chosen products in order; empty = automatic (the offers category / in-stock products).</summary>
    public List<int> ProductIds { get; set; } = [];
}

public sealed class HeroContent
{
    public string Eyebrow { get; set; } = "أكثر من ٢٠ عامًا في صناعة المناديل الفاخرة";
    public string TitleStart { get; set; } = "معاك";
    public string TitleHighlight { get; set; } = "بكل";
    public string TitleEnd { get; set; } = "الأصناف";
    public string Text { get; set; } = "مناديل وجه، رول مطبخ ورول تواليت بجودة فائقة ونعومة تليق بكل يوم في بيتك.";
    public string PrimaryLabel { get; set; } = "تسوّق الآن";
    public string PrimaryUrl { get; set; } = "/shop/";
    public string? SecondaryLabel { get; set; } = "تواصل معنا";
    public string SecondaryUrl { get; set; } = "#contact";
    /// <summary>The product linked under the hero as "in the video"; null hides the chip.</summary>
    public int? FeaturedProductId { get; set; } = SceneArt.Promo.ProductId;
    /// <summary>What fills the hero: <see cref="HeroMedia"/> Brand (the original video), Video (uploaded) or Image.</summary>
    public string Media { get; set; } = HeroMedia.Brand;
    /// <summary>An uploaded picture: the hero picture in Image mode, the cover of an uploaded video in Video mode.</summary>
    public string? Image { get; set; }
    /// <summary>An uploaded video (MP4 or WebM), shown in Video mode.</summary>
    public string? Video { get; set; }
}

public static class HeroMedia
{
    public const string Brand = "brand";
    public const string Video = "video";
    public const string Image = "image";
}

public sealed class BannerContent
{
    public bool Show { get; set; } = true;
    public string Title { get; set; } = "اكتشف أقوى العروض\nعلى باقات التوفير";
    public string? Text { get; set; } = "باقات مختارة من منتجات أضواء بيروت — مثالية للبيت والمكتب.";
    public string ButtonLabel { get; set; } = "تسوّق العروض";
    public string ButtonUrl { get; set; } = "/product-category/%D8%B9%D8%B1%D9%88%D8%B6/";
    /// <summary>Background picture; null = the store's own photo of the hanging pack. Also the cover of the video.</summary>
    public string? Image { get; set; }
    /// <summary><see cref="HeroMedia.Image"/> (the picture) or <see cref="HeroMedia.Video"/> (the uploaded video).</summary>
    public string Media { get; set; } = HeroMedia.Image;
    /// <summary>An uploaded background video (MP4 or WebM), shown in Video mode.</summary>
    public string? Video { get; set; }
}

public sealed class TitledText
{
    public string Title { get; set; } = "";
    public string? Text { get; set; }
}

public sealed class PrivateLabelContent
{
    public bool Show { get; set; } = true;
    public string Eyebrow { get; set; } = "العلامة التجارية الخاصة";
    public string TitleStart { get; set; } = "مناديل تحمل";
    public string TitleHighlight { get; set; } = "اسم مشروعك";
    public string Text { get; set; } = "هل تمتلك كافيه، مطعم، فندق أو مؤسسة؟ نصمّم ونطبع عبوات المناديل الورقية بشعارك ومواصفاتك الخاصة، لتعزيز هوية مشروعك وتقديم تجربة مميزة لعملائك.";
    /// <summary>Four audience chips (cafés, restaurants, hotels, companies); a blank one is hidden.</summary>
    public List<string> Audience { get; set; } = ["كافيهات", "مطاعم", "فنادق", "شركات ومؤسسات"];
    /// <summary>Four benefit tiles; a blank title hides the tile.</summary>
    public List<TitledText> Features { get; set; } =
    [
        new() { Title = "تصميم مخصص للغلاف", Text = "شعارك وألوانك على كل عبوة" },
        new() { Title = "جودة عالية في التصنيع", Text = "خبرة تتجاوز ٢٠ عامًا في الورق الصحي" },
        new() { Title = "كميات مرنة", Text = "تُحدَّد حسب احتياج مشروعك" },
        new() { Title = "تسليم سريع", Text = "داخل الأردن وخارجه" }
    ];
    public string ButtonLabel { get; set; } = "اطلب عرض سعر";
    /// <summary>Main picture; null = the store's office photo. Also the cover of the main video.</summary>
    public string? Image { get; set; }
    /// <summary>The main frame shows <see cref="HeroMedia.Image"/> (the picture) or <see cref="HeroMedia.Video"/> (the uploaded video).</summary>
    public string Media { get; set; } = HeroMedia.Image;
    /// <summary>An uploaded video (MP4 or WebM) for the main frame, shown in Video mode.</summary>
    public string? Video { get; set; }
    /// <summary>Small overlapping picture; null = the hand-pulling photo.</summary>
    public string? InsetImage { get; set; }
}

public sealed class StatContent
{
    /// <summary>"20+", "3" or a word ("عالميًا"); a leading number counts up on scroll.</summary>
    public string Value { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Text { get; set; }
}

public sealed class AboutContent
{
    public bool Show { get; set; } = true;
    public string Title { get; set; } = "شركة أضواء بيروت لصناعة الورق الصحي";
    public string Lead { get; set; } = "شركة أردنية ذات مسؤولية محدودة، تملك خبرة تمتد لأكثر من ٢٠ عامًا في مجال صناعة المناديل الورقية الفاخرة. امتدت منتجاتنا الورقية الصحية عالية الجودة حول العالم، مع الحفاظ على اللمسة الشخصية والاهتمام الذي يقدّره عملاؤنا.";
    public List<StatContent> Stats { get; set; } =
    [
        new() { Value = "20+", Title = "سنة خبرة", Text = "أكثر من عقدين من الخبرة في صناعة المناديل الورقية الفاخرة." },
        new() { Value = "3", Title = "طبقات نعومة", Text = "لب الخشب يُعالج لإنتاج أوراق ناعمة، متينة وصحية للاستعمال اليومي." },
        new() { Value = "عالميًا", Title = "شحن دولي", Text = "نوفّر جميع التسهيلات لضمان وصول المنتجات بسرعة وكفاءة عالية." }
    ];
}

public sealed class WhyContent
{
    public bool Show { get; set; } = true;
    public string Title { get; set; } = "لماذا أضواء بيروت؟";
    public string? Subtitle { get; set; } = "هدفنا الأول هو الجودة — من المادة الخام حتى باب بيتك";
    /// <summary>Six reason cards; a blank title hides the card.</summary>
    public List<TitledText> Items { get; set; } =
    [
        new() { Title = "الإنتاج بالعلامة التجارية الخاصة بك", Text = "نتمكن من تلبية طلبات العملاء بإنتاج مخصص يحمل علاماتهم التجارية الخاصة، مع ضمان جودة عالية وأسعار منافسة تلبي احتياجات السوق." },
        new() { Title = "المواد الخام", Text = "يُعَدّ لب الخشب المادة الخام الرئيسية في صناعة ورق المناديل، حيث يتم معالجته لإنتاج أوراق ناعمة، متينة وصحية للاستعمال اليومي." },
        new() { Title = "شهادات الجودة", Text = "حصلت شركتنا على عدد كبير من شهادات الجودة والمطابقة المعترف بها، مما يعزز مكانتها في أسواق الشرق الأوسط وأوروبا." },
        new() { Title = "المنتجات المميزة", Text = "تتميز منتجاتنا من مناديل الوجه، المطبخ، والتواليت بجودتها العالية، مما يجعلها مناسبة لجميع الاستخدامات اليومية داخل المنازل والمرافق العامة." },
        new() { Title = "الجودة مضمونة", Text = "هدفنا الأول هو الجودة، حيث نحرص على تقديم منتجات ورقية عالية المستوى، تلبي احتياجات العملاء وتتفوق بمعاييرها في الأسواق." },
        new() { Title = "الدعم الفني", Text = "يمكنكم التواصل معنا في أي وقت عبر قنواتنا المختلفة، حيث نوفر دعماً متواصلاً وخدمة عملاء مميزة لتلبية جميع استفساراتكم واحتياجاتكم." }
    ];
}

public sealed class ReviewItem
{
    public string Name { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class ReviewsContent
{
    public bool Show { get; set; } = true;
    public string Title { get; set; } = "ماذا يقول عملاؤنا";
    /// <summary>Google reviews as published on beirutlights.com, quoted verbatim; all five are 5-star.</summary>
    public List<ReviewItem> Items { get; set; } =
    [
        new() { Name = "Sara Alsoos", Text = "Thank you for the great products you provide Best of the best" },
        new() { Name = "ام احمد", Text = "خامة جميع الأنواع ممتازة جداً ، ومحارم ماستر خصوصاً من أفضل أنواع المحارم ، والتعامل عندهم جداً لطيف ومريح الاستقبال عندهم جداً ممتاز ولطيف ، انتم الأفضل بالتوفيق" },
        new() { Name = "Yazan Suboh", Text = "منتجات مرتبة وتعامل جداً جداً ممتاز وافضل انواع المحارم بالسوق ، انتم الافضل" },
        new() { Name = "Jamela Masáda", Text = "من افضل واجود انواع الفاين 👌♥️" },
        new() { Name = "David Shkokani", Text = "احسن فاين بالبلد واحسن خدمة" }
    ];
}

/// <summary>Loads and saves <see cref="HomeContent"/> (cached; a save applies from the next request).</summary>
public sealed class HomeContentStore(IServiceScopeFactory scopes, IMemoryCache cache)
{
    public const string Key = "home";
    private const string CacheKey = "settings:home";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public HomeContent Load() => cache.GetOrCreate(CacheKey, entry =>
    {
        entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
        using var scope = scopes.CreateScope();
        var row = scope.ServiceProvider.GetRequiredService<StoreDbContext>().Settings.AsNoTracking().FirstOrDefault(s => s.Key == Key);
        return Normalize(row is null ? null : TryParse(row.Value));
    })!;

    public async Task SaveAsync(StoreDbContext db, HomeContent content, CancellationToken ct = default)
    {
        var value = JsonSerializer.Serialize(Normalize(content), Json);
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

    /// <summary>Back to the original homepage copy and pictures.</summary>
    public async Task ResetAsync(StoreDbContext db, CancellationToken ct = default)
    {
        await db.Settings.Where(s => s.Key == Key).ExecuteDeleteAsync(ct);
        cache.Remove(CacheKey);
    }

    private static HomeContent? TryParse(string json)
    {
        try { return JsonSerializer.Deserialize<HomeContent>(json, Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Fixed-size lists keep their slots (each slot has its own icon on the page).</summary>
    public static HomeContent Normalize(HomeContent? content)
    {
        var c = content ?? new HomeContent();
        var d = new HomeContent();
        c.Hero ??= d.Hero;
        // Older saves had no mode: a saved picture meant "show the picture".
        if (c.Hero.Media is not (HeroMedia.Brand or HeroMedia.Video or HeroMedia.Image))
            c.Hero.Media = c.Hero.Image is not null ? HeroMedia.Image : HeroMedia.Brand;
        c.Categories ??= d.Categories;
        c.Offer ??= d.Offer;
        if (c.Offer.Media is not (HeroMedia.Image or HeroMedia.Video)) c.Offer.Media = HeroMedia.Image;
        if (c.PrivateLabel.Media is not (HeroMedia.Image or HeroMedia.Video)) c.PrivateLabel.Media = HeroMedia.Image;
        c.Bundles ??= d.Bundles;
        c.Products ??= d.Products;
        c.PrivateLabel ??= d.PrivateLabel;
        c.About ??= d.About;
        c.Why ??= d.Why;
        c.Rooms ??= d.Rooms;
        c.Reviews ??= d.Reviews;
        c.Contact ??= d.Contact;
        c.Bundles.ProductIds ??= [];
        c.Products.ProductIds ??= [];
        c.PrivateLabel.Audience = Fit(c.PrivateLabel.Audience, 4, () => "");
        c.PrivateLabel.Features = Fit(c.PrivateLabel.Features, 4, () => new TitledText());
        c.About.Stats = Fit(c.About.Stats, 3, () => new StatContent());
        c.Why.Items = Fit(c.Why.Items, 6, () => new TitledText());
        c.Reviews.Items = [.. (c.Reviews.Items ?? []).Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Name) && !string.IsNullOrWhiteSpace(r.Text)).Take(ReviewsLimit)];
        return c;
    }

    public const int ReviewsLimit = 12;

    private static List<T> Fit<T>(List<T>? list, int size, Func<T> blank)
    {
        var result = (list ?? []).Take(size).Select(x => x ?? blank()).ToList();
        while (result.Count < size) result.Add(blank());
        return result;
    }
}
