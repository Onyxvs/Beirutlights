using System.Net;
using BeirutLights.Web.Services.Admin;
using Microsoft.EntityFrameworkCore;

namespace BeirutLights.Web.Tests;

/// <summary>The About and Contact page editors, and the store contact details they control.</summary>
public sealed partial class AdminTests
{
    [Fact]
    public async Task Managers_edit_the_about_page()
    {
        var support = await StaffAsync("aboutdesk@example.com", StaffRoles.Support);
        Assert.Contains("/account/access-denied/", (await support.GetAsync("/admin/pages/about/")).Headers.Location!.ToString());

        var manager = await StaffAsync("about@example.com", StaffRoles.Manager);
        var response = await SaveEditorAsync(manager, "/admin/pages/about/", new()
        {
            ["Title"] = "قصتنا منذ عشرين عامًا",
            ["Body"] = "الفقرة الأولى.\n\nالفقرة <i>الثانية</i>.",
            ["Pillars[1].Title"] = "",                 // second card hidden
            ["Pillars[0].LinkLabel"] = "تسوّق",
            ["Pillars[0].LinkUrl"] = "/shop/",
            ["ShowCta"] = "false",
        });
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(response));

        var about = await NewClient().GetStringAsync("/about-us/");
        Assert.Contains("قصتنا منذ عشرين عامًا", about);
        Assert.Contains("<p class=\"prose__lead\">الفقرة الأولى.</p>", about);
        Assert.Contains("<p>الفقرة &lt;i&gt;الثانية&lt;/i&gt;.</p>", about);
        Assert.DoesNotContain("مناديل فاخرة", about);
        Assert.Contains("href=\"/shop/\">تسوّق", about);
        Assert.DoesNotContain("cta-band", about);

        // An unsafe link is refused and nothing changes.
        var bad = await SaveEditorAsync(manager, "/admin/pages/about/", new() { ["Title"] = "لن يُحفظ", ["Pillars[0].LinkUrl"] = "javascript:alert(1)" });
        Assert.Contains("الرابط يبدأ بـ", await bad.Content.ReadAsStringAsync());
        Assert.DoesNotContain("لن يُحفظ", await NewClient().GetStringAsync("/about-us/"));

        await PostAsync(manager, "/admin/pages/about/", "/admin/pages/about/reset/");
        Assert.Contains("الارتقاء بمستوى الراحة اليومية", await NewClient().GetStringAsync("/about-us/"));
    }

    [Fact]
    public async Task Admins_change_the_store_contact_details_everywhere_and_managers_only_the_headings()
    {
        var admin = await StaffAsync("contactadmin@example.com", StaffRoles.Admin);
        var response = await SaveEditorAsync(admin, "/admin/pages/contact/", new()
        {
            ["Page.Title"] = "نحن بخدمتك",
            ["Details.Phone"] = "+962 6 555 1234",
            ["Details.Email"] = "sales@beirutlights.com",
            ["Details.XUrl"] = "",                     // X link removed everywhere
        });
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(response));

        var contact = await NewClient().GetStringAsync("/contact/");
        Assert.Contains("نحن بخدمتك", contact);
        Assert.Contains("+962 6 555 1234", contact);
        Assert.Contains("mailto:sales@beirutlights.com", contact);
        Assert.DoesNotContain("x.com/beirut_lights", contact);
        var home = await NewClient().GetStringAsync("/");
        Assert.Contains("https://wa.me/96265551234", home);        // header/footer/WhatsApp follow the new number
        Assert.Contains("tel:+96265551234", WebUtility.HtmlDecode(home)); // Razor writes "+" as &#x2B; in attributes
        Assert.DoesNotContain("x.com/beirut_lights", home);

        // Invalid details are refused.
        var bad = await SaveEditorAsync(admin, "/admin/pages/contact/", new() { ["Details.Email"] = "not-an-email", ["Details.FacebookUrl"] = "http://insecure.example/" });
        var badHtml = await bad.Content.ReadAsStringAsync();
        Assert.Contains("البريد الإلكتروني غير صالح", badHtml);
        Assert.Contains("رابط يبدأ بـ https://", badHtml);

        // A manager can change the headings but not the details, even by posting them.
        var manager = await StaffAsync("contactmanager@example.com", StaffRoles.Manager);
        Assert.Contains("يمكن لمدير النظام فقط", await manager.GetStringAsync("/admin/pages/contact/"));
        var managed = await SaveEditorAsync(manager, "/admin/pages/contact/", new() { ["Page.Title"] = "تواصل الآن", ["Details.Phone"] = "+962 7 0000 0000" });
        Assert.Equal(HttpStatusCode.Redirect, managed.StatusCode);
        contact = await NewClient().GetStringAsync("/contact/");
        Assert.Contains("تواصل الآن", contact);
        Assert.Contains("+962 6 555 1234", contact);
        Assert.DoesNotContain("+962 7 0000 0000", contact);

        var audit = await ScalarAsync(db => db.AuditLog.Select(a => a.Action + " " + a.UserEmail).ToListAsync());
        Assert.Contains("brand.update contactadmin@example.com", audit);
        Assert.DoesNotContain("brand.update contactmanager@example.com", audit);
    }

    [Fact]
    public async Task Managers_edit_the_shop_page_and_the_wording_of_every_product_page()
    {
        const string productUrl = "/product/%d8%a8%d9%8a%d8%b1%d9%88%d8%aa/";
        Assert.Contains("إضافة إلى السلة", await NewClient().GetStringAsync(productUrl));
        Assert.DoesNotContain("shop-notice", await NewClient().GetStringAsync("/shop/"));

        var manager = await StaffAsync("shoppage@example.com", StaffRoles.Manager);
        var response = await SaveEditorAsync(manager, "/admin/pages/shop/", new()
        {
            ["Shop.Title"] = "تسوّق منتجاتنا",
            ["Shop.Lead"] = "كل المناديل في مكان واحد",
            ["Shop.NoticeText"] = "توصيل مجاني للطلبات الكبيرة",
            ["Shop.NoticeLinkLabel"] = "العروض",
            ["Shop.NoticeLinkUrl"] = "/product-category/عروض/",
            ["Shop.EmptyTitle"] = "لم نجد شيئًا",
            ["Shop.ShowSearch"] = "false",
            ["Product.AddToCartLabel"] = "أضف للسلة",
            ["Product.BuyNote"] = "",
            ["Product.Highlights[0].Title"] = "توصيل لكل المملكة",
            ["Product.Highlights[0].Text"] = "خلال يومين",
            ["Product.ShowInquiry"] = "false",
            ["Product.RelatedTitle"] = "قد يعجبك أيضًا",
        });
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(response));

        var shop = await NewClient().GetStringAsync("/shop/");
        Assert.Contains("<h1 class=\"display display--sm\">تسوّق منتجاتنا</h1>", shop);
        Assert.Contains("كل المناديل في مكان واحد", shop);
        Assert.Contains("توصيل مجاني للطلبات الكبيرة", shop);
        Assert.Contains(">العروض</a>", shop);
        Assert.DoesNotContain("id=\"shop-q\"", shop);
        Assert.Contains("لم نجد شيئًا", await NewClient().GetStringAsync("/shop/?s=zzzzqqq"));

        var product = await NewClient().GetStringAsync(productUrl);
        Assert.Contains("أضف للسلة", product);
        Assert.DoesNotContain("buy-note", product);
        Assert.Contains("<strong>توصيل لكل المملكة</strong><small>خلال يومين</small>", product);
        Assert.DoesNotContain("<dt>للاستفسار</dt>", product);
        Assert.Contains(">تسوّق منتجاتنا</a>", product);          // breadcrumb follows the shop title
        Assert.DoesNotContain("منتجات ذات صلة", product);

        var bad = await SaveEditorAsync(manager, "/admin/pages/shop/", new() { ["Shop.Title"] = "لن يُحفظ", ["Shop.NoticeLinkUrl"] = "javascript:alert(1)" });
        Assert.Contains("الرابط يبدأ بـ", await bad.Content.ReadAsStringAsync());
        Assert.DoesNotContain("لن يُحفظ", await NewClient().GetStringAsync("/shop/"));

        await PostAsync(manager, "/admin/pages/shop/", "/admin/pages/shop/reset/");
        Assert.Contains("إضافة إلى السلة", await NewClient().GetStringAsync(productUrl));
        Assert.DoesNotContain("shop-notice", await NewClient().GetStringAsync("/shop/"));
    }

    [Fact]
    public async Task Managers_edit_the_cart_and_checkout_wording()
    {
        var manager = await StaffAsync("cartpage@example.com", StaffRoles.Manager);
        var response = await SaveEditorAsync(manager, "/admin/pages/cart/", new()
        {
            ["Cart.Title"] = "سلّتي",
            ["Cart.EmptyTitle"] = "لا شيء هنا بعد",
            ["Cart.CheckoutLabel"] = "اطلب الآن",
            ["Cart.Note"] = "التوصيل خلال يومين",
            ["Cart.ShowCoupon"] = "false",
            ["Checkout.Title"] = "أكمل طلبك",
            ["Checkout.CodTitle"] = "نقدًا عند التسليم",
            ["Checkout.PlaceLabel"] = "أرسل الطلب",
            ["Checkout.PlaceNote"] = "",
        });
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(response));

        var shopper = NewClient();
        Assert.Contains("لا شيء هنا بعد", await shopper.GetStringAsync("/cart/"));
        await shopper.GetAsync("/cart/add/?add-to-cart=1210&quantity=1");
        var cart = await shopper.GetStringAsync("/cart/");
        Assert.Contains("<h1 class=\"cart-title\">سلّتي", cart);
        Assert.Contains("اطلب الآن", cart);
        Assert.Contains("التوصيل خلال يومين", cart);
        Assert.DoesNotContain("id=\"coupon-code\"", cart);

        var checkout = await shopper.GetStringAsync("/checkout/");
        Assert.Contains("<h1 class=\"co-title\">أكمل طلبك</h1>", checkout);
        Assert.Contains("<b>نقدًا عند التسليم</b>", checkout);
        Assert.Contains("data-place>أرسل الطلب</button>", checkout);
        Assert.DoesNotContain("بالضغط على «تأكيد الطلب»", checkout);
        Assert.Contains(">سلّتي</a>", checkout);

        // A required button text cannot be blanked.
        var bad = await SaveEditorAsync(manager, "/admin/pages/cart/", new() { ["Checkout.PlaceLabel"] = " " });
        Assert.Contains("هذا الحقل مطلوب", await bad.Content.ReadAsStringAsync());

        await PostAsync(manager, "/admin/pages/cart/", "/admin/pages/cart/reset/");
        Assert.Contains("data-place>تأكيد الطلب</button>", await shopper.GetStringAsync("/checkout/"));
        Assert.Contains("id=\"coupon-code\"", await shopper.GetStringAsync("/cart/"));
    }

    [Fact]
    public async Task Managers_edit_the_account_and_wishlist_wording()
    {
        var manager = await StaffAsync("accountpage@example.com", StaffRoles.Manager);
        var response = await SaveEditorAsync(manager, "/admin/pages/account/", new()
        {
            ["LoginTitle"] = "ادخل إلى حسابك",
            ["RegisterLead"] = "",
            ["Greeting"] = "مرحبًا",
            ["Notice"] = "خصم خاص لأعضاء الموقع",
            ["OrdersEmptyText"] = "لا طلبات حتى الآن",
            ["WishlistTitle"] = "منتجاتي المحفوظة",
            ["WishlistEmptyText"] = "احفظ ما يعجبك هنا",
        });
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(response));

        Assert.Contains("<h1>ادخل إلى حسابك</h1>", await NewClient().GetStringAsync("/account/login/"));
        Assert.DoesNotContain("احفظ عناوينك وتابع طلباتك", await NewClient().GetStringAsync("/account/register/"));

        var overview = await manager.GetStringAsync("/account/");
        Assert.Contains("<h1>مرحبًا ", overview);
        Assert.Contains("خصم خاص لأعضاء الموقع", overview);
        Assert.Contains("منتجاتي المحفوظة", overview);              // tile and side menu follow the wishlist title
        Assert.Contains("لا طلبات حتى الآن", await manager.GetStringAsync("/account/orders/"));
        var wishlist = await manager.GetStringAsync("/account/wishlist/");
        Assert.Contains("<h1>منتجاتي المحفوظة</h1>", wishlist);
        Assert.Contains("احفظ ما يعجبك هنا", wishlist);

        await PostAsync(manager, "/admin/pages/account/", "/admin/pages/account/reset/");
        Assert.Contains("<h1>تسجيل الدخول</h1>", await NewClient().GetStringAsync("/account/login/"));
        Assert.DoesNotContain("acc-notice", await manager.GetStringAsync("/account/"));
    }

    [Fact]
    public async Task Header_menu_and_footer_are_edited_once_and_change_every_page()
    {
        // Defaults: the original menu, with the current page marked (product pages mark the shop link).
        var product = await NewClient().GetStringAsync("/product/%d8%a8%d9%8a%d8%b1%d9%88%d8%aa/");
        Assert.Matches("href=\"/shop/\" aria-current=\"page\">المتجر<", product);
        Assert.Contains(">علامتك الخاصة<", product);

        var manager = await StaffAsync("layout@example.com", StaffRoles.Manager);
        var response = await SaveEditorAsync(manager, "/admin/pages/layout/", new()
        {
            ["HeaderLinks[1].Label"] = "تسوّق",
            ["HeaderLinks[3].Label"] = "",            // "علامتك الخاصة" removed
            ["HeaderLinks[3].Url"] = "",
            ["HeaderLinks[6].Label"] = "الجملة",      // a new link in an empty row
            ["HeaderLinks[6].Url"] = "/contact/",
            ["FooterColumn1.Title"] = "منتجاتنا",
            ["Copyright"] = "© {year} أضواء بيروت",
            ["ShowFooterSearch"] = "false",
        });
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, await ErrorsAsync(response));

        foreach (var url in new[] { "/", "/shop/", "/about-us/" })
        {
            var html = await NewClient().GetStringAsync(url);
            Assert.Contains(">تسوّق<", html);
            Assert.DoesNotContain(">علامتك الخاصة<", html);
            Assert.Contains(">الجملة<", html);
            Assert.Contains("<h2>منتجاتنا</h2>", html);
            Assert.Contains($"© {DateTime.UtcNow.AddHours(3).Year} أضواء بيروت", html);
            Assert.DoesNotContain("footer-search", html);
        }
        // The "contact" page now matches two links; the longest path wins and only one is marked.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(await NewClient().GetStringAsync("/contact/"), "site-nav__link\" href=\"[^\"]+\" aria-current"));

        var bad = await SaveEditorAsync(manager, "/admin/pages/layout/", new() { ["HeaderLinks[0].Url"] = "javascript:alert(1)" });
        Assert.Contains("الرابط يبدأ بـ", await bad.Content.ReadAsStringAsync());

        await PostAsync(manager, "/admin/pages/layout/", "/admin/pages/layout/reset/");
        var reset = await NewClient().GetStringAsync("/");
        Assert.Contains(">علامتك الخاصة<", reset);
        Assert.Contains("footer-search", reset);
    }
}
