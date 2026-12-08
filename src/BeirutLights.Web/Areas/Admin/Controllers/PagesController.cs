using System.ComponentModel.DataAnnotations;
using BeirutLights.Web.Data;
using BeirutLights.Web.Options;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Areas.Admin.Controllers;

public sealed record ContactPageEditModel(ContactPageContent Page, StoreContactDetails Details, bool CanEditDetails);

public sealed record ShopPagesEditModel(ShopPageContent Shop, ProductPageContent Product);

public sealed record CartPagesEditModel(CartPageContent Cart, CheckoutPageContent Checkout);

/// <summary>
/// The About, Contact, shop/product, cart/checkout and account/wishlist page texts and the header/footer (admins and managers). The store's phone, emails, address and links on the
/// contact editor change the whole site, so only admins can save those.
/// </summary>
[Route("admin/pages")]
[Authorize(Policy = StaffRoles.CanManageCatalog)]
public sealed class PagesController(StoreDbContext db, PageContentStore pages, IOptionsSnapshot<BrandOptions> brand, AuditLog audit) : AdminControllerBase
{
    private const int MaxTextLength = 3000;

    [HttpGet("")]
    public IActionResult Index() => RedirectToAction(nameof(About));

    // ------------------------------------------------------------------ About

    [HttpGet("about")]
    public IActionResult About()
    {
        Title("صفحة من نحن");
        return View(pages.Load<AboutPageContent>(AboutPageContent.Key));
    }

    [HttpPost("about")]
    public async Task<IActionResult> SaveAbout(AboutPageContent page, CancellationToken ct)
    {
        Title("صفحة من نحن");
        // Blank fields are allowed (a blank card title hides the card); the rules below replace the automatic ones.
        ModelState.Clear();
        page.Normalize();
        Required("Title", page.Title);
        if (page.ShowSpecialties) Required("SpecialtiesTitle", page.SpecialtiesTitle);
        if (page.ShowCta)
        {
            Required("CtaTitle", page.CtaTitle);
            if (!string.IsNullOrWhiteSpace(page.CtaLabel)) Link("CtaUrl", page.CtaUrl);
        }
        for (var i = 0; i < page.Pillars.Count; i++)
            if (!string.IsNullOrWhiteSpace(page.Pillars[i].Title) && !string.IsNullOrWhiteSpace(page.Pillars[i].LinkLabel))
                Link($"Pillars[{i}].LinkUrl", page.Pillars[i].LinkUrl);
        TooLong(page.Body, page.Title, page.Mission.Text, page.Vision.Text, page.CtaTitle);
        foreach (var p in page.Pillars) TooLong(p.Title, p.Text);
        if (!ModelState.IsValid) return View("About", page);

        await pages.SaveAsync(db, AboutPageContent.Key, page, ct);
        await audit.WriteAsync("page.update", "Page", "about", $"“{page.Title}”", ct);
        Flash("تم حفظ صفحة «من نحن». التغييرات ظاهرة الآن على الموقع.");
        return RedirectToAction(nameof(About));
    }

    [HttpPost("about/reset")]
    public async Task<IActionResult> ResetAbout(CancellationToken ct)
    {
        await pages.ResetAsync(db, AboutPageContent.Key, ct);
        await audit.WriteAsync("page.reset", "Page", "about", "back to the original text", ct);
        Flash("تمت إعادة صفحة «من نحن» إلى نصها الأصلي.");
        return RedirectToAction(nameof(About));
    }

    // ------------------------------------------------------------------ Contact

    [HttpGet("contact")]
    public IActionResult Contact()
    {
        Title("صفحة تواصل معنا");
        return View(new ContactPageEditModel(
            pages.Load<ContactPageContent>(ContactPageContent.Key), StoreContactDetails.From(brand.Value), IsAdmin));
    }

    [HttpPost("contact")]
    public async Task<IActionResult> SaveContact(
        [Bind(Prefix = "Page")] ContactPageContent page, [Bind(Prefix = "Details")] StoreContactDetails details, CancellationToken ct)
    {
        Title("صفحة تواصل معنا");
        ModelState.Clear();
        Required("Page.Title", page.Title);
        TooLong(page.Title, page.Lead, page.Eyebrow);

        // Only admins change the store's contact details; for anyone else the posted values are ignored.
        if (IsAdmin)
        {
            details = Clean(details);
            var digits = details.Phone.Count(char.IsDigit);
            if (digits is < 8 or > 15 || details.Phone.Any(ch => !char.IsDigit(ch) && ch is not ('+' or ' ' or '-')))
                ModelState.AddModelError("Details.Phone", "رقم هاتف غير صحيح، مثل +962 7 9773 3665");
            if (!new EmailAddressAttribute().IsValid(details.Email) || string.IsNullOrEmpty(details.Email))
                ModelState.AddModelError("Details.Email", "البريد الإلكتروني غير صالح.");
            if (details.SecondaryEmail is { } second && !new EmailAddressAttribute().IsValid(second))
                ModelState.AddModelError("Details.SecondaryEmail", "البريد الإلكتروني غير صالح.");
            Required("Details.AddressAr", details.AddressAr);
            foreach (var (key, url) in new[] { ("Details.MapUrl", details.MapUrl), ("Details.FacebookUrl", details.FacebookUrl), ("Details.InstagramUrl", details.InstagramUrl), ("Details.XUrl", details.XUrl) })
                if (url is not null && !(Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https"))
                    ModelState.AddModelError(key, "رابط يبدأ بـ https:// أو اتركه فارغًا.");
        }
        else details = StoreContactDetails.From(brand.Value);

        if (!ModelState.IsValid) return View("Contact", new ContactPageEditModel(page, details, IsAdmin));

        await pages.SaveAsync(db, ContactPageContent.Key, page, ct);
        if (IsAdmin)
        {
            var before = StoreContactDetails.From(brand.Value);
            await pages.SaveAsync(db, StoreContactDetails.Key, details, ct);
            if (System.Text.Json.JsonSerializer.Serialize(before) != System.Text.Json.JsonSerializer.Serialize(details))
                await audit.WriteAsync("brand.update", "Settings", "contact", $"phone {details.Phone}, email {details.Email}, address {details.AddressAr}", ct);
        }
        await audit.WriteAsync("page.update", "Page", "contact", $"“{page.Title}”", ct);
        Flash("تم حفظ صفحة «تواصل معنا». التغييرات ظاهرة الآن على الموقع.");
        return RedirectToAction(nameof(Contact));
    }

    [HttpPost("contact/reset")]
    public async Task<IActionResult> ResetContact(CancellationToken ct)
    {
        // Resets the page headings only; contact details are never reset from here by accident.
        await pages.ResetAsync(db, ContactPageContent.Key, ct);
        await audit.WriteAsync("page.reset", "Page", "contact", "back to the original text", ct);
        Flash("تمت إعادة عناوين صفحة «تواصل معنا» إلى نصها الأصلي.");
        return RedirectToAction(nameof(Contact));
    }

    // ------------------------------------------------------------------ Shop & product pages

    [HttpGet("shop")]
    public IActionResult Shop()
    {
        Title("صفحة المتجر وصفحة المنتج");
        return View(new ShopPagesEditModel(pages.Load<ShopPageContent>(ShopPageContent.Key), pages.Load<ProductPageContent>(ProductPageContent.Key)));
    }

    [HttpPost("shop")]
    public async Task<IActionResult> SaveShop(
        [Bind(Prefix = "Shop")] ShopPageContent shop, [Bind(Prefix = "Product")] ProductPageContent product, CancellationToken ct)
    {
        Title("صفحة المتجر وصفحة المنتج");
        ModelState.Clear();
        Required("Shop.Title", shop.Title);
        if (!string.IsNullOrWhiteSpace(shop.NoticeText) && !string.IsNullOrWhiteSpace(shop.NoticeLinkLabel))
            Link("Shop.NoticeLinkUrl", shop.NoticeLinkUrl?.Trim());
        Required("Product.AddToCartLabel", product.AddToCartLabel);
        if (product.RelatedCount is < 1 or > ProductPageContent.MaxRelated)
            ModelState.AddModelError("Product.RelatedCount", $"من 1 إلى {ProductPageContent.MaxRelated}.");
        TooLong(shop.Title, shop.Lead, shop.MetaDescription, shop.NoticeText, shop.EmptyText, product.BuyNote);
        foreach (var h in product.Highlights ?? []) TooLong(h?.Title, h?.Text);
        if (!ModelState.IsValid) return View("Shop", new ShopPagesEditModel(shop, product));

        shop.NoticeLinkUrl = shop.NoticeLinkUrl?.Trim();
        await pages.SaveAsync(db, ShopPageContent.Key, shop, ct);
        await pages.SaveAsync(db, ProductPageContent.Key, product, ct);
        await audit.WriteAsync("page.update", "Page", "shop", $"“{shop.Title}”, button “{product.AddToCartLabel}”", ct);
        Flash("تم حفظ صفحة المتجر وصفحة المنتج. التغييرات ظاهرة الآن على الموقع.");
        return RedirectToAction(nameof(Shop));
    }

    [HttpPost("shop/reset")]
    public async Task<IActionResult> ResetShop(CancellationToken ct)
    {
        await pages.ResetAsync(db, ShopPageContent.Key, ct);
        await pages.ResetAsync(db, ProductPageContent.Key, ct);
        await audit.WriteAsync("page.reset", "Page", "shop", "back to the original text", ct);
        Flash("تمت إعادة نصوص المتجر وصفحة المنتج إلى الأصل.");
        return RedirectToAction(nameof(Shop));
    }

    // ------------------------------------------------------------------ Cart & checkout pages

    [HttpGet("cart")]
    public IActionResult Cart()
    {
        Title("السلة وإتمام الطلب");
        return View(new CartPagesEditModel(pages.Load<CartPageContent>(CartPageContent.Key), pages.Load<CheckoutPageContent>(CheckoutPageContent.Key)));
    }

    [HttpPost("cart")]
    public async Task<IActionResult> SaveCart(
        [Bind(Prefix = "Cart")] CartPageContent cart, [Bind(Prefix = "Checkout")] CheckoutPageContent checkout, CancellationToken ct)
    {
        Title("السلة وإتمام الطلب");
        ModelState.Clear();
        Required("Cart.CheckoutLabel", cart.CheckoutLabel);
        Required("Checkout.PlaceLabel", checkout.PlaceLabel);
        TooLong(cart.EmptyText, cart.Note, checkout.CodText, checkout.PlaceNote, checkout.ThanksText);
        if (!ModelState.IsValid) return View("Cart", new CartPagesEditModel(cart, checkout));

        await pages.SaveAsync(db, CartPageContent.Key, cart, ct);
        await pages.SaveAsync(db, CheckoutPageContent.Key, checkout, ct);
        await audit.WriteAsync("page.update", "Page", "cart", $"“{cart.Title}” / “{checkout.Title}”", ct);
        Flash("تم حفظ صفحتي السلة وإتمام الطلب. التغييرات ظاهرة الآن على الموقع.");
        return RedirectToAction(nameof(Cart));
    }

    [HttpPost("cart/reset")]
    public async Task<IActionResult> ResetCart(CancellationToken ct)
    {
        await pages.ResetAsync(db, CartPageContent.Key, ct);
        await pages.ResetAsync(db, CheckoutPageContent.Key, ct);
        await audit.WriteAsync("page.reset", "Page", "cart", "back to the original text", ct);
        Flash("تمت إعادة نصوص السلة وإتمام الطلب إلى الأصل.");
        return RedirectToAction(nameof(Cart));
    }

    // ------------------------------------------------------------------ Account & wishlist pages

    [HttpGet("account")]
    public IActionResult Account()
    {
        Title("صفحات الحساب والمفضلة");
        return View(pages.Load<AccountPageContent>(AccountPageContent.Key));
    }

    [HttpPost("account")]
    public async Task<IActionResult> SaveAccount(AccountPageContent account, CancellationToken ct)
    {
        Title("صفحات الحساب والمفضلة");
        ModelState.Clear();
        TooLong(account.LoginLead, account.RegisterLead, account.Notice, account.OrdersEmptyText, account.AddressesEmptyText, account.WishlistEmptyText);
        if (!ModelState.IsValid) return View("Account", account);

        await pages.SaveAsync(db, AccountPageContent.Key, account, ct);
        await audit.WriteAsync("page.update", "Page", "account", $"“{account.LoginTitle}” / “{account.WishlistTitle}”", ct);
        Flash("تم حفظ صفحات الحساب والمفضلة. التغييرات ظاهرة الآن على الموقع.");
        return RedirectToAction(nameof(Account));
    }

    [HttpPost("account/reset")]
    public async Task<IActionResult> ResetAccount(CancellationToken ct)
    {
        await pages.ResetAsync(db, AccountPageContent.Key, ct);
        await audit.WriteAsync("page.reset", "Page", "account", "back to the original text", ct);
        Flash("تمت إعادة نصوص الحساب والمفضلة إلى الأصل.");
        return RedirectToAction(nameof(Account));
    }

    // ------------------------------------------------------------------ Header & footer

    [HttpGet("layout")]
    public IActionResult HeaderFooter()
    {
        Title("الهيدر والفوتر");
        return View(pages.Load<SiteChromeContent>(SiteChromeContent.Key));
    }

    [HttpPost("layout")]
    public async Task<IActionResult> SaveLayout(SiteChromeContent chrome, CancellationToken ct)
    {
        Title("الهيدر والفوتر");
        ModelState.Clear();
        var rows = new List<(string Key, NavLink Link)>();
        void Collect(string prefix, List<NavLink>? links)
        {
            for (var i = 0; i < (links?.Count ?? 0); i++) rows.Add(($"{prefix}[{i}]", links![i] ?? new NavLink()));
        }
        Collect("HeaderLinks", chrome.HeaderLinks);
        Collect("FooterColumn1.Links", chrome.FooterColumn1?.Links);
        Collect("FooterColumn2.Links", chrome.FooterColumn2?.Links);
        foreach (var (key, link) in rows)
        {
            var hasLabel = !string.IsNullOrWhiteSpace(link.Label);
            if (hasLabel && !HomeContent.IsSafeLink(link.Url?.Trim())) ModelState.AddModelError($"{key}.Url", "الرابط يبدأ بـ / أو # أو https://");
            else if (!hasLabel && !string.IsNullOrWhiteSpace(link.Url)) ModelState.AddModelError($"{key}.Label", "اكتب نص الرابط أو امسح الرابط.");
        }
        if (!(chrome.HeaderLinks ?? []).Any(l => !string.IsNullOrWhiteSpace(l?.Label)))
            ModelState.AddModelError("", "القائمة العلوية تحتاج رابطًا واحدًا على الأقل.");
        TooLong(chrome.FooterText, chrome.Copyright);
        if (!ModelState.IsValid) return View("HeaderFooter", chrome);

        chrome.Normalize();
        await pages.SaveAsync(db, SiteChromeContent.Key, chrome, ct);
        await audit.WriteAsync("page.update", "Page", "layout", $"menu: {string.Join(" | ", chrome.HeaderLinks.Select(l => l.Label))}", ct);
        Flash("تم حفظ الهيدر والفوتر. التغييرات ظاهرة الآن في كل صفحات الموقع.");
        return RedirectToAction(nameof(HeaderFooter));
    }

    [HttpPost("layout/reset")]
    public async Task<IActionResult> ResetLayout(CancellationToken ct)
    {
        await pages.ResetAsync(db, SiteChromeContent.Key, ct);
        await audit.WriteAsync("page.reset", "Page", "layout", "back to the original menu and footer", ct);
        Flash("تمت إعادة الهيدر والفوتر إلى الأصل.");
        return RedirectToAction(nameof(HeaderFooter));
    }

    private bool IsAdmin => User.IsInRole(StaffRoles.Admin);

    private static StoreContactDetails Clean(StoreContactDetails d)
    {
        static string? Opt(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        return new StoreContactDetails
        {
            Phone = (d.Phone ?? "").Trim(),
            Email = (d.Email ?? "").Trim(),
            SecondaryEmail = Opt(d.SecondaryEmail),
            AddressAr = (d.AddressAr ?? "").Trim(),
            MapUrl = Opt(d.MapUrl),
            FacebookUrl = Opt(d.FacebookUrl),
            InstagramUrl = Opt(d.InstagramUrl),
            XUrl = Opt(d.XUrl)
        };
    }

    private void Required(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) ModelState.AddModelError(key, "هذا الحقل مطلوب.");
    }

    private void Link(string key, string? url)
    {
        if (!HomeContent.IsSafeLink(url)) ModelState.AddModelError(key, "الرابط يبدأ بـ / أو # أو https://");
    }

    private void TooLong(params string?[] texts)
    {
        if (texts.Any(t => t?.Length > MaxTextLength)) ModelState.AddModelError("", $"أحد النصوص أطول من {MaxTextLength} حرف.");
    }
}
