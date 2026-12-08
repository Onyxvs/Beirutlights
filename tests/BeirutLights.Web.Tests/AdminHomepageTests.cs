using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BeirutLights.Web.Tests;

/// <summary>The homepage editor (/admin/homepage/): texts, pictures, product picks, hidden sections, reset.</summary>
public sealed partial class AdminTests
{
    private const int Freez = 510;

    [Fact]
    public async Task Managers_edit_the_homepage_and_support_staff_cannot()
    {
        var support = await StaffAsync("help@example.com", StaffRoles.Support);
        Assert.Contains("/account/access-denied/", (await support.GetAsync("/admin/homepage/")).Headers.Location!.ToString());

        var manager = await StaffAsync("editor@example.com", StaffRoles.Manager);
        var editor = await manager.GetStringAsync("/admin/homepage/");
        Assert.Contains("معاك", editor);        // the form starts with the live copy
        Assert.Contains("صفحات الموقع", await manager.GetStringAsync("/admin/")); // in the admin menu

        var response = await SaveHomepageAsync(manager, new()
        {
            ["Hero.TitleStart"] = "مناديل",
            ["Hero.TitleHighlight"] = "<b>ناعمة</b>",       // shown as text, never as HTML
            ["Hero.TitleEnd"] = "لكل البيت",
            ["Hero.PrimaryLabel"] = "اطلب الآن",
            ["Hero.PrimaryUrl"] = "/product-category/%D8%B9%D8%B1%D9%88%D8%B6/",
            ["Offer.Title"] = "عرض الشتاء\nخصم على الباقات",
            ["Why.Show"] = "false",                         // unticked: the browser sends only the hidden "false"
            ["Reviews.Items[0].Name"] = "",                 // first review removed
            ["Products.ProductIds"] = $"{Freez}",           // only فريز in the products block
            ["PrivateLabel.Features[3].Title"] = "",        // fourth tile hidden
        });
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(response));

        var home = await NewClient().GetStringAsync("/");
        Assert.Contains("مناديل <span>&lt;b&gt;ناعمة&lt;/b&gt;</span><br />لكل البيت", home);
        Assert.Contains(">اطلب الآن<", home);
        Assert.Contains("عرض الشتاء<br />خصم على الباقات", home);
        Assert.DoesNotContain("لماذا أضواء بيروت؟", home);
        Assert.DoesNotContain("Sara Alsoos", home);
        Assert.Contains("ام احمد", home);
        Assert.DoesNotContain("تسليم سريع", home);
        Assert.Contains("تصميم مخصص للغلاف", home);

        // The products block holds exactly the picked product.
        var products = Regex.Match(home, "id=\"products\".*?</section>", RegexOptions.Singleline).Value;
        Assert.Contains($"add-to-cart={Freez}", products);
        Assert.Single(Regex.Matches(products, "add-to-cart="));

        var audit = await ScalarAsync(db => db.AuditLog.Select(a => a.Action + " " + a.UserEmail).ToListAsync());
        Assert.Contains("homepage.update editor@example.com", audit);
    }

    [Fact]
    public async Task Homepage_editor_rejects_unsafe_links_and_fake_images_and_keeps_the_old_content()
    {
        var admin = await StaffAsync("owner@example.com", StaffRoles.Admin);

        var badLink = await SaveHomepageAsync(admin, new() { ["Hero.PrimaryUrl"] = "javascript:alert(1)", ["Hero.TitleStart"] = "لن يُحفظ" });
        Assert.Equal(HttpStatusCode.OK, badLink.StatusCode);
        Assert.Contains("الرابط يبدأ بـ / أو # أو https://", await badLink.Content.ReadAsStringAsync());

        var fakeImage = await SaveHomepageAsync(admin, new() { ["Hero.TitleStart"] = "لن يُحفظ" },
            ("offerImage", "banner.png", Encoding.UTF8.GetBytes("not an image")));
        Assert.Contains("الصيغ المسموحة", await fakeImage.Content.ReadAsStringAsync());
        Assert.False(Directory.Exists(HomeUploadsDir) && Directory.EnumerateFiles(HomeUploadsDir).Any());

        var home = await NewClient().GetStringAsync("/");
        Assert.DoesNotContain("لن يُحفظ", home);
        Assert.Contains("الأصناف", home);
    }

    [Fact]
    public async Task Uploaded_homepage_pictures_replace_the_defaults_and_reset_restores_everything()
    {
        var admin = await StaffAsync("pics@example.com", StaffRoles.Admin);

        var saved = await SaveHomepageAsync(admin, new() { ["Hero.Eyebrow"] = "جديد" },
            ("heroImage", "hero.png", TinyPng), ("plImage", "pl.png", TinyPng));
        Assert.True(saved.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(saved));

        var home = await NewClient().GetStringAsync("/");
        var heroPicture = Regex.Match(home, "class=\"hm-hero__poster\" src=\"(/uploads/home/[0-9a-f]{32}\\.png)\"").Groups[1].Value;
        Assert.NotEmpty(heroPicture);
        Assert.DoesNotContain("data-promo-video", home);          // the picture replaces the video
        Assert.Contains("في الصورة", home);
        Assert.Matches("hm-pl__photo\"[^>]*>\\s*<img src=\"/uploads/home/", home);
        Assert.Equal(HttpStatusCode.OK, (await NewClient().GetAsync(heroPicture)).StatusCode);

        // Saving again without a new file keeps the pictures (they are never taken from the form).
        await SaveHomepageAsync(admin, new() { ["Hero.Eyebrow"] = "جديد ٢" });
        Assert.Contains(heroPicture, await NewClient().GetStringAsync("/"));

        // "Back to the original picture" for one image only.
        await SaveHomepageAsync(admin, new() { ["resetHeroImage"] = "true" });
        home = await NewClient().GetStringAsync("/");
        Assert.Contains("data-promo-video", home);
        Assert.Matches("hm-pl__photo\"[^>]*>\\s*<img src=\"/uploads/home/", home);

        var reset = await PostAsync(admin, "/admin/homepage/", "/admin/homepage/reset/");
        Assert.Equal(HttpStatusCode.Redirect, reset.StatusCode);
        home = await NewClient().GetStringAsync("/");
        Assert.Contains("أكثر من ٢٠ عامًا في صناعة المناديل الفاخرة", home);
        Assert.DoesNotContain("/uploads/home/", home);
    }

    [Fact]
    public async Task An_uploaded_hero_video_plays_instead_of_the_brand_video()
    {
        var admin = await StaffAsync("video@example.com", StaffRoles.Admin);
        // The first bytes of an MP4 file ("ftyp" box); the server checks the content, not the file name.
        byte[] mp4 = [0, 0, 0, 0x20, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m', 0, 0, 2, 0];

        // Not a video: refused, nothing saved.
        var bad = await SaveHomepageAsync(admin, new(), ("heroVideo", "clip.mp4", TinyPng));
        Assert.Contains("MP4 أو WebM", await bad.Content.ReadAsStringAsync());
        // "Uploaded video" chosen without a video: refused.
        bad = await SaveHomepageAsync(admin, new() { ["Hero.Media"] = "video" });
        Assert.Contains("ارفع فيديو", await bad.Content.ReadAsStringAsync());

        // Uploading a video switches the hero to it; a picture uploaded with it becomes its cover.
        var saved = await SaveHomepageAsync(admin, new(), ("heroVideo", "clip.mp4", mp4), ("heroImage", "cover.png", TinyPng));
        Assert.True(saved.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(saved));
        var home = await NewClient().GetStringAsync("/");
        var video = Regex.Match(home, "data-src=\"(/uploads/home/[0-9a-f]{32}\\.mp4)\"").Groups[1].Value;
        Assert.NotEmpty(video);
        Assert.DoesNotContain("beirut-lights-lifestyle", home);
        Assert.Matches("class=\"hm-hero__poster\" src=\"/uploads/home/[0-9a-f]{32}\\.png\"", home);
        Assert.Contains("data-promo-toggle", home);
        var served = await NewClient().GetAsync(video);
        Assert.Equal("video/mp4", served.Content.Headers.ContentType?.MediaType);
        var file = Path.Combine(HomeUploadsDir, Path.GetFileName(video));
        Assert.True(File.Exists(file));

        // Switching to the picture keeps the video for later.
        await SaveHomepageAsync(admin, new() { ["Hero.Media"] = "image" });
        home = await NewClient().GetStringAsync("/");
        Assert.DoesNotContain("data-promo-video", home);
        Assert.Contains("في الصورة", home);

        // Deleting the video removes the file; the shown mode is unaffected.
        await SaveHomepageAsync(admin, new() { ["resetHeroVideo"] = "true" });
        Assert.False(File.Exists(file));
        Assert.Contains("في الصورة", await NewClient().GetStringAsync("/"));

        await PostAsync(admin, "/admin/homepage/", "/admin/homepage/reset/");
        Assert.Contains("beirut-lights-lifestyle", await NewClient().GetStringAsync("/"));
    }

    [Fact]
    public async Task The_offer_banner_plays_an_uploaded_video_over_its_picture()
    {
        var admin = await StaffAsync("offervideo@example.com", StaffRoles.Admin);
        byte[] webm = [0x1A, 0x45, 0xDF, 0xA3, 0x9F, 0x42, 0x86, 0x81, 0x01, 0x42, 0xF7, 0x81, 0x01];
        Assert.DoesNotContain("data-banner-video", await NewClient().GetStringAsync("/"));

        var bad = await SaveHomepageAsync(admin, new() { ["Offer.Media"] = "video" });
        Assert.Contains("ارفع فيديو، أو اختر الصورة", await bad.Content.ReadAsStringAsync());

        var saved = await SaveHomepageAsync(admin, new(), ("offerVideo", "offer.webm", webm));
        Assert.True(saved.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(saved));
        var home = await NewClient().GetStringAsync("/");
        var video = Regex.Match(home, "data-banner-video data-src=\"(/uploads/home/[0-9a-f]{32}\\.webm)\"").Groups[1].Value;
        Assert.NotEmpty(video);
        Assert.Contains("data-banner-toggle", home);
        Assert.Contains("class=\"hm-offer\" style=\"background-image:", home); // the picture stays as the cover
        Assert.Contains("beirut-lights-lifestyle", home);                       // the hero is untouched

        // Back to the picture: the video is kept but not shown; deleting it removes the file.
        await SaveHomepageAsync(admin, new() { ["Offer.Media"] = "image" });
        Assert.DoesNotContain("data-banner-video", await NewClient().GetStringAsync("/"));
        var file = Path.Combine(HomeUploadsDir, Path.GetFileName(video));
        Assert.True(File.Exists(file));
        await SaveHomepageAsync(admin, new() { ["resetOfferVideo"] = "true" });
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task The_private_label_photo_can_be_a_video()
    {
        var admin = await StaffAsync("plvideo@example.com", StaffRoles.Admin);
        byte[] mp4 = [0, 0, 0, 0x20, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0, 0, 0, 0];

        var bad = await SaveHomepageAsync(admin, new() { ["PrivateLabel.Media"] = "video" });
        Assert.Contains("ارفع فيديو، أو اختر الصورة", await bad.Content.ReadAsStringAsync());

        var saved = await SaveHomepageAsync(admin, new(), ("plVideo", "pl.mp4", mp4));
        Assert.True(saved.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(saved));
        var home = await NewClient().GetStringAsync("/");
        var photo = Regex.Match(home, "<figure class=\"hm-pl__photo\"[^>]*>.*?</figure>", RegexOptions.Singleline).Value;
        Assert.Contains("data-banner", photo);
        Assert.Matches("class=\"hm-pl__video\".*data-src=\"/uploads/home/[0-9a-f]{32}\\.mp4\"", photo.Replace("\n", " "));
        Assert.Contains("<img", photo);                       // the picture stays as the cover
        Assert.DoesNotContain("data-banner-video", Regex.Match(home, "<div class=\"hm-offer\".*?</section>", RegexOptions.Singleline).Value);

        // Removing the video goes back to the picture and deletes the file.
        var video = Regex.Match(photo, "/uploads/home/[0-9a-f]{32}\\.mp4").Value;
        var file = Path.Combine(HomeUploadsDir, Path.GetFileName(video));
        Assert.True(File.Exists(file));
        await SaveHomepageAsync(admin, new() { ["resetPlVideo"] = "true" });
        Assert.False(File.Exists(file));
        Assert.DoesNotContain("hm-pl__video", await NewClient().GetStringAsync("/"));
    }

    [Fact]
    public void Stored_homepage_content_keeps_one_slot_per_icon()
    {
        var c = HomeContentStore.Normalize(new HomeContent { Why = new WhyContent { Items = [new() { Title = "واحد" }] } });
        Assert.Equal(6, c.Why.Items.Count);
        Assert.Equal("واحد", c.Why.Items[0].Title);
        Assert.Equal(4, c.PrivateLabel.Features.Count);
        Assert.Equal(3, c.About.Stats.Count);
        Assert.True(HomeContent.IsSafeLink("/shop/"));
        Assert.True(HomeContent.IsSafeLink("#contact"));
        Assert.True(HomeContent.IsSafeLink("https://wa.me/962797733665"));
        Assert.False(HomeContent.IsSafeLink("javascript:alert(1)"));
        Assert.False(HomeContent.IsSafeLink("//evil.example/"));
        Assert.False(HomeContent.IsSafeLink(" "));
    }

    /// <summary>The validation messages on a re-shown form, for a readable test failure.</summary>
    private static async Task<string> ErrorsAsync(HttpResponseMessage response) =>
        string.Join(" | ", Regex.Matches(await response.Content.ReadAsStringAsync(), "<span class=\"acc-error\">([^<]+)</span>|<li>([^<]+)</li>")
            .Select(m => m.Value));

    private string HomeUploadsDir => Path.Combine(_factory.Services.GetRequiredService<ImageUploads>().Root, "home");

    /// <summary>
    /// Submits the editor the way a browser would: every field as currently shown on the page, with the given
    /// changes (a null value removes the field, like an unticked checkbox). "Products.ProductIds" replaces all picks.
    /// </summary>
    private static Task<HttpResponseMessage> SaveHomepageAsync(HttpClient client, Dictionary<string, string?> changes,
        params (string Name, string FileName, byte[] Bytes)[] files) => SaveEditorAsync(client, "/admin/homepage/", changes, files);

    /// <summary>Like a browser: reads the editor form at <paramref name="url"/>, applies the changes and posts it back.</summary>
    private static async Task<HttpResponseMessage> SaveEditorAsync(HttpClient client, string url, Dictionary<string, string?> changes,
        params (string Name, string FileName, byte[] Bytes)[] files)
    {
        var page = await client.GetStringAsync(url);
        var form = Regex.Match(page, "<form class=\"adm-form\".*?</form>", RegexOptions.Singleline).Value;
        var fields = new List<(string, string)>();

        foreach (Match input in Regex.Matches(form, "<input [^>]*>"))
        {
            var tag = input.Value;
            var name = Attr(tag, "name");
            var type = Attr(tag, "type") ?? "text";
            if (name is null || name == "__RequestVerificationToken" || type == "file" || Regex.IsMatch(tag, @"\sdisabled[\s=/>]")) continue;
            if (type is "checkbox" or "radio" && !tag.Contains("checked")) continue;
            fields.Add((name, WebUtility.HtmlDecode(Attr(tag, "value") ?? "")));
        }
        foreach (Match area in Regex.Matches(form, "<textarea [^>]*name=\"([^\"]+)\"[^>]*>(.*?)</textarea>", RegexOptions.Singleline))
            fields.Add((area.Groups[1].Value, WebUtility.HtmlDecode(area.Groups[2].Value)));
        foreach (Match select in Regex.Matches(form, "<select name=\"([^\"]+)\">(.*?)</select>", RegexOptions.Singleline))
        {
            var chosen = Regex.Match(select.Groups[2].Value, "<option value=\"([^\"]*)\" selected");
            fields.Add((select.Groups[1].Value, chosen.Success ? chosen.Groups[1].Value : ""));
        }

        foreach (var (key, value) in changes)
        {
            fields.RemoveAll(f => f.Item1 == key);
            if (value is not null) fields.Add((key, value));
        }
        return await PostMultipartAsync(client, url, url, [.. fields], files);
    }

    private static string? Attr(string tag, string name) =>
        Regex.Match(tag, $"\\s{name}=\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : null;
}
