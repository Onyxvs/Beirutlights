using System.Collections;
using System.Reflection;
using BeirutLights.Web.Data;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BeirutLights.Web.Areas.Admin.Controllers;

public sealed record HomepageEditModel(HomeContent Content, IReadOnlyList<Product> Products);

/// <summary>Homepage texts, pictures, product picks and section visibility. Admins and managers.</summary>
[Route("admin/homepage")]
[Authorize(Policy = StaffRoles.CanManageCatalog)]
public sealed class HomepageController(
    StoreDbContext db, HomeContentStore store, ICatalogService catalog, ImageUploads uploads, AuditLog audit) : AdminControllerBase
{
    public const int MaxPickedProducts = 12;
    private const int MaxTextLength = 1500;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Title("الصفحة الرئيسية");
        return View(new HomepageEditModel(store.Load(), (await catalog.GetCatalogAsync(ct)).Products));
    }

    /// <summary>One save can carry four pictures and three videos (web.config allows 220 MB on IIS).</summary>
    private const long MaxUpload = 4 * ImageUploads.MaxBytes + 3 * ImageUploads.MaxVideoBytes + 1024 * 1024;

    [HttpPost("")]
    [RequestSizeLimit(MaxUpload)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUpload)]
    public async Task<IActionResult> Save(
        HomeContent content,
        IFormFile? heroImage, IFormFile? offerImage, IFormFile? plImage, IFormFile? plInsetImage, IFormFile? heroVideo, IFormFile? offerVideo, IFormFile? plVideo,
        bool resetHeroImage, bool resetOfferImage, bool resetPlImage, bool resetPlInsetImage, bool resetHeroVideo, bool resetOfferVideo, bool resetPlVideo,
        CancellationToken ct)
    {
        Title("الصفحة الرئيسية");
        var products = (await catalog.GetCatalogAsync(ct)).Products;
        var ids = products.Select(p => p.Id).ToHashSet();
        var stored = store.Load();
        // Blank fields are allowed here (a blank title hides that card, blank review slots are skipped), so the
        // framework's automatic "required" checks for non-nullable strings are dropped; the rules below apply instead.
        ModelState.Clear();
        content = HomeContentStore.Normalize(content);
        TrimAll(content);

        // Texts
        if (string.IsNullOrWhiteSpace(content.Hero.TitleStart + content.Hero.TitleHighlight + content.Hero.TitleEnd))
            ModelState.AddModelError("Hero.TitleStart", "اكتب عنوان الواجهة.");
        if (string.IsNullOrWhiteSpace(content.Hero.PrimaryLabel)) ModelState.AddModelError("Hero.PrimaryLabel", "اكتب نص الزر.");
        Link("Hero.PrimaryUrl", content.Hero.PrimaryUrl);
        if (!string.IsNullOrWhiteSpace(content.Hero.SecondaryLabel)) Link("Hero.SecondaryUrl", content.Hero.SecondaryUrl);
        if (content.Offer.Show)
        {
            Required("Offer.Title", content.Offer.Title);
            Required("Offer.ButtonLabel", content.Offer.ButtonLabel);
            Link("Offer.ButtonUrl", content.Offer.ButtonUrl);
        }
        foreach (var (key, section) in new (string, SectionText)[]
                 {
                     ("Categories", content.Categories), ("Bundles", content.Bundles), ("Products", content.Products),
                     ("Rooms", content.Rooms), ("Contact", content.Contact)
                 })
            if (section.Show) Required($"{key}.Title", section.Title);
        if (content.PrivateLabel.Show) Required("PrivateLabel.TitleStart", content.PrivateLabel.TitleStart + content.PrivateLabel.TitleHighlight);
        if (content.PrivateLabel.Show) Required("PrivateLabel.ButtonLabel", content.PrivateLabel.ButtonLabel);
        if (content.About.Show) Required("About.Title", content.About.Title);
        if (content.Why.Show) Required("Why.Title", content.Why.Title);
        if (content.Reviews.Show) Required("Reviews.Title", content.Reviews.Title);
        if (LongestText(content) > MaxTextLength) ModelState.AddModelError("", $"أحد النصوص أطول من {MaxTextLength} حرف.");

        // Products: only real catalog products, no repeats.
        content.Bundles.ProductIds = [.. content.Bundles.ProductIds.Where(ids.Contains).Distinct().Take(MaxPickedProducts)];
        content.Products.ProductIds = [.. content.Products.ProductIds.Where(ids.Contains).Distinct().Take(MaxPickedProducts)];
        if (content.Hero.FeaturedProductId is { } featured && !ids.Contains(featured)) content.Hero.FeaturedProductId = null;

        // Pictures: check every upload before saving any, so a rejected form leaves no stray files.
        var files = new (string Key, IFormFile? File)[] { ("heroImage", heroImage), ("offerImage", offerImage), ("plImage", plImage), ("plInsetImage", plInsetImage) };
        foreach (var (key, file) in files)
            if (file is { Length: > 0 } && await uploads.CheckAsync(file, ct) is { } problem)
                ModelState.AddModelError(key, problem);
        foreach (var (key, file) in new[] { ("heroVideo", heroVideo), ("offerVideo", offerVideo), ("plVideo", plVideo) })
            if (file is { Length: > 0 } && await uploads.CheckVideoAsync(file, ct) is { } videoProblem)
                ModelState.AddModelError(key, videoProblem);

        // The chosen hero needs its file: uploaded now, or already saved and not being removed.
        var willHaveVideo = heroVideo is { Length: > 0 } || (!resetHeroVideo && stored.Hero.Video is not null);
        var willHaveImage = heroImage is { Length: > 0 } || (!resetHeroImage && stored.Hero.Image is not null);
        // A new upload while the original video is chosen means "show this"; removing the shown file goes back to it.
        if (content.Hero.Media == HeroMedia.Brand && heroVideo is { Length: > 0 }) content.Hero.Media = HeroMedia.Video;
        else if (content.Hero.Media == HeroMedia.Brand && heroImage is { Length: > 0 }) content.Hero.Media = HeroMedia.Image;
        if (content.Hero.Media == HeroMedia.Video && !willHaveVideo)
        {
            if (resetHeroVideo) content.Hero.Media = HeroMedia.Brand;
            else ModelState.AddModelError("heroVideo", "ارفع فيديو، أو اختر عرضًا آخر.");
        }
        if (content.Hero.Media == HeroMedia.Image && !willHaveImage)
        {
            if (resetHeroImage) content.Hero.Media = HeroMedia.Brand;
            else ModelState.AddModelError("heroImage", "ارفع صورة، أو اختر عرضًا آخر.");
        }

        // Offer banner and private-label photo: a new video means "play it"; without a video they show the picture.
        content.Offer.Media = PictureOrVideo(content.Offer.Media, "offerVideo", offerVideo, resetOfferVideo, stored.Offer.Video);
        content.PrivateLabel.Media = PictureOrVideo(content.PrivateLabel.Media, "plVideo", plVideo, resetPlVideo, stored.PrivateLabel.Video);

        // File URLs never come from the form: keep the stored ones unless replaced or reset.
        content.Hero.Video = stored.Hero.Video;
        content.Hero.Image = stored.Hero.Image;
        content.Offer.Image = stored.Offer.Image;
        content.Offer.Video = stored.Offer.Video;
        content.PrivateLabel.Video = stored.PrivateLabel.Video;
        content.PrivateLabel.Image = stored.PrivateLabel.Image;
        content.PrivateLabel.InsetImage = stored.PrivateLabel.InsetImage;

        if (!ModelState.IsValid) return View("Index", new HomepageEditModel(content, products));

        content.Hero.Image = await Picture(heroImage, resetHeroImage, content.Hero.Image, ct);
        content.Hero.Video = heroVideo is { Length: > 0 } ? await uploads.SaveHomeVideoAsync(heroVideo, ct) : resetHeroVideo ? null : content.Hero.Video;
        content.Offer.Image = await Picture(offerImage, resetOfferImage, content.Offer.Image, ct);
        content.Offer.Video = await Video(offerVideo, resetOfferVideo, content.Offer.Video, ct);
        content.PrivateLabel.Video = await Video(plVideo, resetPlVideo, content.PrivateLabel.Video, ct);
        content.PrivateLabel.Image = await Picture(plImage, resetPlImage, content.PrivateLabel.Image, ct);
        content.PrivateLabel.InsetImage = await Picture(plInsetImage, resetPlInsetImage, content.PrivateLabel.InsetImage, ct);

        await store.SaveAsync(db, content, ct);
        // Videos are large: drop a replaced or removed one.
        if (stored.Hero.Video != content.Hero.Video) uploads.DeleteHomeFile(stored.Hero.Video);
        if (stored.Offer.Video != content.Offer.Video) uploads.DeleteHomeFile(stored.Offer.Video);
        if (stored.PrivateLabel.Video != content.PrivateLabel.Video) uploads.DeleteHomeFile(stored.PrivateLabel.Video);
        var hidden = new[]
        {
            ("الأصناف", content.Categories.Show), ("العروض", content.Offer.Show), ("الباقات", content.Bundles.Show),
            ("المنتجات", content.Products.Show), ("العلامة الخاصة", content.PrivateLabel.Show), ("من نحن", content.About.Show),
            ("لماذا", content.Why.Show), ("الغرف", content.Rooms.Show), ("الآراء", content.Reviews.Show)
        }.Where(s => !s.Item2).Select(s => s.Item1).ToList();
        await audit.WriteAsync("homepage.update", "Homepage", "home",
            $"hero ({content.Hero.Media}) “{content.Hero.TitleStart} {content.Hero.TitleHighlight} {content.Hero.TitleEnd}”, hidden: {(hidden.Count == 0 ? "—" : string.Join("، ", hidden))}", ct);
        Flash("تم حفظ الصفحة الرئيسية. التغييرات ظاهرة الآن على الموقع.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("reset")]
    public async Task<IActionResult> Reset(CancellationToken ct)
    {
        await store.ResetAsync(db, ct);
        await audit.WriteAsync("homepage.reset", "Homepage", "home", "back to the original homepage", ct);
        Flash("تمت إعادة الصفحة الرئيسية إلى محتواها الأصلي.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<string?> Picture(IFormFile? file, bool reset, string? current, CancellationToken ct) =>
        file is { Length: > 0 } ? await uploads.SaveHomeImageAsync(file, ct) : reset ? null : current;

    private async Task<string?> Video(IFormFile? file, bool reset, string? current, CancellationToken ct) =>
        file is { Length: > 0 } ? await uploads.SaveHomeVideoAsync(file, ct) : reset ? null : current;

    /// <summary>The picture/video choice of a block, given what will be stored after this save.</summary>
    private string PictureOrVideo(string chosen, string key, IFormFile? upload, bool reset, string? storedVideo)
    {
        if (upload is { Length: > 0 }) return HeroMedia.Video;
        var willHaveVideo = !reset && storedVideo is not null;
        if (chosen != HeroMedia.Video || willHaveVideo) return chosen;
        if (!reset) ModelState.AddModelError(key, "ارفع فيديو، أو اختر الصورة.");
        return HeroMedia.Image;
    }

    private void Required(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) ModelState.AddModelError(key, "هذا الحقل مطلوب ما دام القسم ظاهرًا.");
    }

    private void Link(string key, string? url)
    {
        if (!HomeContent.IsSafeLink(url)) ModelState.AddModelError(key, "الرابط يبدأ بـ / أو # أو https://");
    }

    /// <summary>Trims every text field in the content (nested objects and lists included).</summary>
    private static void TrimAll(object node)
    {
        foreach (var prop in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanRead || prop.GetIndexParameters().Length > 0) continue;
            var value = prop.GetValue(node);
            if (value is string s && prop.CanWrite) prop.SetValue(node, s.Trim());
            else if (value is List<string> strings) for (var i = 0; i < strings.Count; i++) strings[i] = (strings[i] ?? "").Trim();
            else if (value is IEnumerable list and not string) { foreach (var item in list) if (item is not null && !item.GetType().IsPrimitive) TrimAll(item); }
            else if (value is not null && value.GetType().Namespace == typeof(HomeContent).Namespace) TrimAll(value);
        }
    }

    private static int LongestText(object node)
    {
        var longest = 0;
        foreach (var prop in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetIndexParameters().Length > 0) continue;
            var value = prop.GetValue(node);
            longest = Math.Max(longest, value switch
            {
                string s => s.Length,
                IEnumerable<string> strings => strings.Select(x => x?.Length ?? 0).DefaultIfEmpty().Max(),
                IEnumerable list => list.Cast<object?>().Where(x => x is not null && !x.GetType().IsPrimitive).Select(x => LongestText(x!)).DefaultIfEmpty().Max(),
                not null when value.GetType().Namespace == typeof(HomeContent).Namespace => LongestText(value),
                _ => 0
            });
        }
        return longest;
    }
}
