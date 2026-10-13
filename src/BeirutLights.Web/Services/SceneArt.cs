namespace BeirutLights.Web.Services;

/// <summary>A locally optimised packshot (transparent WebP) exported at several widths.</summary>
public sealed record SceneImage(string BasePath, int[] Widths, int Width, int Height)
{
    public string Src(int width) => $"{BasePath}-{width}.webp";
    public string Default => Src(Widths[^1] >= 960 ? 960 : Widths[0]);
    public string Srcset => string.Join(", ", Widths.Select(w => $"{Src(w)} {w}w"));
}

/// <summary>
/// Scene colours sampled from a product's real packaging: a two-stop background (Base1 → Base2) and four
/// ambient glow colours. Emitted as CSS custom properties so the scroll timeline can tween between scenes.
/// </summary>
public sealed record Palette(string Base1, string Base2, string C1, string C2, string C3, string C4)
{
    public string CssVars => $"--b1:{Base1};--b2:{Base2};--c1:{C1};--c2:{C2};--c3:{C3};--c4:{C4}";
}

/// <summary>A product beat in a cinematic scene. Facts are taken from the product's own store description.</summary>
public sealed record SceneBeat(int ProductId, SceneImage Image, string GlowHex, string Mood, IReadOnlyList<string> Facts, Palette Palette);

/// <summary>A floating background packshot of a real catalog product (decorative depth layer).</summary>
public sealed record Floater(string Src, int Width, int Height, bool Far, string Slot);

/// <summary>
/// The brand's promotional video, re-encoded for the web without its audio track (1080p for wide screens,
/// 720p for laptops and tablets, 480p for phones). The poster is the clip's closing frame, which shows the
/// packs together.
/// </summary>
public sealed record PromoVideo(
    string HdSrc, string Src, string MobileSrc, string LargePoster, string Poster, string MobilePoster,
    int Width, int Height, int ProductId, Palette Palette);

public sealed record CategoryArt(string Slug, SceneImage Image, bool OnLightPanel, string Layout, string? Blurb, string Tone);

public sealed record EnvironmentShot(SceneImage Image, string Title, string Caption, string Alt, Palette Palette);

/// <summary>
/// Art direction for the homepage. This only selects which real catalog products appear in which
/// scene, and which local images represent them. Names, prices, stock and links always come from
/// the live catalog; a beat whose product is no longer in the catalog is skipped.
/// </summary>
public static class SceneArt
{
    private static SceneImage Pack(string name, int w, int h) => new($"/images/scene/{name}", [640, 960, 1400], w, h);

    /// <summary>Hero and close-up product: العراقة – 180 (gold packaging matches the palette).</summary>
    public static readonly SceneBeat Hero = new(
        1798,
        Pack("araqa-180-open", 1400, 1176),
        "#ffe2b0",
        "ذهبي دافئ",
        [
            "مقاس كبير ١٨ × ١٩ سم",
            "سليلوز طبيعي غير معاد تدويره",
            "معقمة بتقنية الأشعة فوق البنفسجية",
            "١٠ باكيتات · ١٨٠ منديلًا في كل باكيت"
        ],
        new("#2a1458", "#0f1f57", "#ff8a5c", "#22d3ee", "#ff5fa2", "#fcd34d"));

    /// <summary>
    /// Homepage hero video. It features Master and فيروز packs; فيروز – 500 (ID 1209) is the clearly
    /// identifiable catalog product, so the hero links to it. Colours are sampled from the video's backgrounds,
    /// so the section blends into the video where it fades out.
    /// </summary>
    public static readonly PromoVideo Promo = new(
        "/video/beirut-lights-promo-1080.mp4",
        "/video/beirut-lights-promo-720.mp4",
        "/video/beirut-lights-promo-480.mp4",
        "/video/beirut-lights-promo-poster-1920.webp",
        "/video/beirut-lights-promo-poster-1280.webp",
        "/video/beirut-lights-promo-poster-854.webp",
        1280, 720, 1209,
        new("#0b2c4d", "#2a1458", "#14b8b8", "#ff8a7a", "#a463f0", "#fb923c"));

    /// <summary>Close-up colours the hero shifts into while scrolling (warmer, matching the gold packaging).</summary>
    public static readonly Palette HeroCloseUp = new("#3a1250", "#1a1660", "#fcd34d", "#ff7a6b", "#a78bfa", "#2dd4bf");

    /// <summary>Finale colours.</summary>
    public static readonly Palette Finale = new("#1d1460", "#3b0f4f", "#ff5fa2", "#fcd34d", "#22d3ee", "#a78bfa");

    /// <summary>
    /// Real catalog packshots floating around the hero at two depths (the far ones are pre-blurred).
    /// They are the products that appear next in the transformation sequence.
    /// </summary>
    public static readonly IReadOnlyList<Floater> HeroFloaters =
    [
        new("/images/scene/freez-500-open-640.webp", 640, 594, false, "a"),
        new("/images/scene/beirut-500-open-640.webp", 640, 658, false, "b"),
        new("/images/scene/masaya-600-open-bokeh-360.webp", 408, 382, true, "c"),
        new("/images/scene/montrosa-500-open-bokeh-360.webp", 408, 401, true, "d")
    ];

    public static readonly IReadOnlyList<Floater> FinaleFloaters =
    [
        new("/images/scene/freez-500-open-bokeh-360.webp", 408, 382, true, "a"),
        new("/images/scene/masaya-600-open-bokeh-360.webp", 408, 382, true, "b"),
        new("/images/scene/montrosa-500-open-bokeh-360.webp", 408, 401, true, "c")
    ];

    /// <summary>The transformation sequence that follows the hero.</summary>
    public static readonly IReadOnlyList<SceneBeat> Transformation =
    [
        new(1210, Pack("beirut-500-open", 1400, 1439), "#bdf3ff", "أزرق بيروت",
            ["ثلاث طبقات متكاملة", "٥٠٠ منديل في العبوة الواحدة"],
            new("#06325e", "#0a5a7d", "#22d3ee", "#60a5fa", "#2dd4bf", "#ff7a6b")),
        new(510, Pack("freez-500-open", 1400, 1299), "#ffd0c8", "قرمزي",
            ["مناديل فردية بمقاس ٢٠ × ١٩ سم", "٥٠٠ منديل · ١٠ عبوات"],
            new("#4a0d2e", "#6b1a2a", "#ff5d73", "#fb923c", "#f472b6", "#fcd34d")),
        new(1208, Pack("montrosa-500-open", 1400, 1373), "#ffd6ea", "وردي",
            ["مقاس كبير ٢١ × ١٩ سم", "٥٠٠ منديل · ١٠ عبوات"],
            new("#4b1048", "#2c1a5c", "#f472b6", "#fda4af", "#fcd34d", "#a78bfa")),
        new(72, Pack("masaya-600-open", 1400, 1299), "#e4d8ff", "بنفسجي ناعم",
            ["مقاس ١٨ × ١٩ سم", "٦٠٠ منديل في العبوة الواحدة"],
            new("#24145c", "#3d1166", "#a78bfa", "#22d3ee", "#f472b6", "#60a5fa"))
    ];

    /// <summary>Category compositions, keyed by the WooCommerce category slug. Blurbs are the live homepage copy.</summary>
    public static readonly IReadOnlyList<CategoryArt> Categories =
    [
        new("مناديل-وجه", new("/images/scene/fayrouz-500-stack", [600, 900], 900, 2010), false, "tall",
            "مناديل وجه ناعمة وقوية بجودة فائقة، تمنح إحساسًا لطيفًا على البشرة مع حماية مضمونة", "rose"),
        new("رول-مطبخ", new("/images/scene/master-kitchen-roll", [640, 1000], 1000, 1062), false, "wide",
            "رول مطبخ عالي الجودة، خامة قوية وامتصاص ممتاز، مثالي للاستخدام اليومي والنظافة الفائقة", "aqua"),
        new("تواليت-رول", new("/images/scene/master-toilet-48", [600, 900], 900, 900), true, "square",
            "راحة فائقة مع رول تواليت عالي الجودة، خامة متينة وملمس ناعم للاستخدام اليومي", "mint"),
        new("عروض", new("/images/scene/master-family-box", [600, 900], 900, 917), true, "square", null, "sun")
    ];

    /// <summary>
    /// Environment photography from the store's own gallery for the hanging tissue product (ID 2734),
    /// so every shot links to that verified product.
    /// </summary>
    public const int EnvironmentProductId = 2734;

    public static readonly IReadOnlyList<EnvironmentShot> Environments =
    [
        new(new("/images/env/hanging-in-use", [720, 1080], 1080, 1350), "في متناول اليد",
            "يأتي مع ٣ علاقات لتسهيل تعليقه في أي مكان.", "يد تسحب منديلًا من عبوة ماستر المعلقة على جدار أبيض",
            new("#062f4a", "#0b4f63", "#22d3ee", "#2dd4bf", "#60a5fa", "#fb923c")),
        new(new("/images/env/hanging-kitchen", [720, 1080], 1080, 1350), "المطبخ",
            "قريب من سطح العمل، جاهز في كل لحظة.", "عبوة ماستر المعلقة في مطبخ خشبي حديث",
            new("#40200c", "#5a2a14", "#fb923c", "#fcd34d", "#ff7a6b", "#2dd4bf")),
        new(new("/images/env/hanging-office", [720, 1080], 1080, 1350), "المكتب",
            "مثالي للاستخدام المنزلي أو المكتبي.", "عبوة ماستر المعلقة على رف مكتب بإضاءة دافئة",
            new("#2e1a10", "#40163d", "#ffb36b", "#ff7a6b", "#a78bfa", "#fcd34d")),
        new(new("/images/env/hanging-bathroom", [720, 1080], 1080, 1350), "الحمّام",
            "نظافة وراحة في كل مرة.", "عبوة ماستر المعلقة على جدار حمّام بتشطيبات رمادية",
            new("#0c2a44", "#1d1d5a", "#60a5fa", "#22d3ee", "#a78bfa", "#2dd4bf"))
    ];

    public static CategoryArt? ForCategory(string slug) =>
        Categories.FirstOrDefault(c => CatalogService.NormalizeSlug(c.Slug) == CatalogService.NormalizeSlug(slug));
}
