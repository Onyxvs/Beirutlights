namespace BeirutLights.Web.Services;

/// <summary>A locally optimised packshot (transparent WebP) exported at several widths.</summary>
public sealed record SceneImage(string BasePath, int[] Widths, int Width, int Height)
{
    public string Src(int width) => $"{BasePath}-{width}.webp";
    public string Default => Src(Widths[^1] >= 960 ? 960 : Widths[0]);
    public string Srcset => string.Join(", ", Widths.Select(w => $"{Src(w)} {w}w"));
}

/// <summary>
/// Scene colours keyed to a product's packaging: a light two-stop pastel wash (Base1 → Base2) and four
/// mid-pastel ambient glow colours. Emitted as CSS custom properties so the scroll timeline can tween between scenes.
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
        "#ffd27a",
        "ذهبي دافئ",
        [
            "مقاس كبير ١٨ × ١٩ سم",
            "سليلوز طبيعي غير معاد تدويره",
            "معقمة بتقنية الأشعة فوق البنفسجية",
            "١٠ باكيتات · ١٨٠ منديلًا في كل باكيت"
        ],
        new("#fff8f1", "#fff5cc", "#ffd98a", "#a6eef5", "#ffc4d6", "#ffe7a3"));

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
        new("#fffefc", "#fff8f1", "#9fe8e0", "#ffc9bc", "#d9ccff", "#a6eef5"));

    /// <summary>Close-up colours the hero shifts into while scrolling (warmer, matching the gold packaging).</summary>
    public static readonly Palette HeroCloseUp = new("#fff5cc", "#ffe4dd", "#ffd27a", "#ffb9a8", "#d8c8ff", "#9ee8da");

    /// <summary>Finale colours.</summary>
    public static readonly Palette Finale = new("#ddf8f0", "#fffefc", "#a3eadf", "#ffc9d8", "#a6e4f7", "#ffe59e");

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
        new(1210, Pack("beirut-500-open", 1400, 1439), "#9cdcff", "أزرق بيروت",
            ["ثلاث طبقات متكاملة", "٥٠٠ منديل في العبوة الواحدة"],
            new("#e6f2ff", "#ddf8ff", "#9ed8ff", "#a6eef5", "#9fe5d6", "#ffc9bc")),
        new(510, Pack("freez-500-open", 1400, 1299), "#ffb4aa", "قرمزي",
            ["مناديل فردية بمقاس ٢٠ × ١٩ سم", "٥٠٠ منديل · ١٠ عبوات"],
            new("#fff0f5", "#ffe4dd", "#ffb3b3", "#ffc8a6", "#ffb8d5", "#ffe59e")),
        new(1208, Pack("montrosa-500-open", 1400, 1373), "#ffbedd", "وردي",
            ["مقاس كبير ٢١ × ١٩ سم", "٥٠٠ منديل · ١٠ عبوات"],
            new("#fff0f5", "#f0e9ff", "#ffb8d8", "#ffd0da", "#ffe4a0", "#d4c4ff")),
        new(72, Pack("masaya-600-open", 1400, 1299), "#d2c2ff", "بنفسجي ناعم",
            ["مقاس ١٨ × ١٩ سم", "٦٠٠ منديل في العبوة الواحدة"],
            new("#e6f2ff", "#f0e9ff", "#cdb9ff", "#a9e6f7", "#ffc2dc", "#b5d2ff"))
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
            new("#ddf8f0", "#ddf8ff", "#9fe5d6", "#a6eef5", "#b5d8ff", "#ffd0b8")),
        new(new("/images/env/hanging-kitchen", [720, 1080], 1080, 1350), "المطبخ",
            "قريب من سطح العمل، جاهز في كل لحظة.", "عبوة ماستر المعلقة في مطبخ خشبي حديث",
            new("#fff8f1", "#fff5cc", "#ffd0a0", "#ffe29a", "#ffbfb0", "#a8e8dc")),
        new(new("/images/env/hanging-office", [720, 1080], 1080, 1350), "المكتب",
            "مثالي للاستخدام المنزلي أو المكتبي.", "عبوة ماستر المعلقة على رف مكتب بإضاءة دافئة",
            new("#fff8f1", "#ffe4dd", "#ffd1a6", "#ffc0b5", "#d6c8ff", "#ffe59e")),
        new(new("/images/env/hanging-bathroom", [720, 1080], 1080, 1350), "الحمّام",
            "نظافة وراحة في كل مرة.", "عبوة ماستر المعلقة على جدار حمّام بتشطيبات رمادية",
            new("#e6f2ff", "#f0e9ff", "#b5d2ff", "#a9e6f7", "#d4c6ff", "#a8ebdd"))
    ];

    public static CategoryArt? ForCategory(string slug) =>
        Categories.FirstOrDefault(c => CatalogService.NormalizeSlug(c.Slug) == CatalogService.NormalizeSlug(slug));
}
