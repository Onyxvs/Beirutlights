# Uploading beirutlights.com (Windows / Plesk / IIS)

This package replaces the WordPress / WooCommerce site on beirutlights.com. Product, category, shop, about
and contact URLs stay the same. Old WordPress links (`/my-account/`, `/wishlist/`, `/wp-admin/`,
`?add-to-cart=…`, `/shop/page/2/`) redirect to the new pages. Product photos keep their old
`/wp-content/uploads/…` addresses: the files are now inside the package.

## Before you start

1. **Back up WordPress** (files and database) from Plesk, so you can switch back if needed.
2. **Hosting needs the .NET 10 runtime:** "ASP.NET Core 10 Runtime / Hosting Bundle". In Plesk, go to
   *Websites & Domains → beirutlights.com → ASP.NET Core* (or ask the host to install it).
   In IIS, the application pool must be set to **No Managed Code**.

## Upload

1. Move or delete the WordPress files from the site root (`httpdocs`), keeping your backup.
2. Unzip `beirutlights-deploy.zip` and upload **everything inside it** to the site root.
3. Give the site's application-pool user **write permission on `App_Data`**. The site stores its database,
   sign-in keys and admin-uploaded photos there. In Plesk, use *File Manager → App_Data → Change Permissions*.
4. Make sure HTTPS is on (*SSL/TLS Certificates → Let's Encrypt*). The site redirects http to https.
5. Open https://beirutlights.com. On the first visit the site creates `App_Data/store.db` and fills the catalog
   from the bundled copy of the store (14 products, identical to WooCommerce on 2026-11-15).

## Create the admin account

On shared hosting there is no terminal, so the first admin is created from the browser:

1. Sign up on the site at `/account/register/` with your own email and a password you choose.
2. While still signed in, open `/account/bootstrap-admin/`. The first account to do this becomes the
   admin (the link only works while no admin exists yet). You are then redirected to `/admin/`.
3. You can add more staff from the admin's Staff page.

If your host does give you a shell, the equivalent command still works:

```
dotnet BeirutLights.Web.dll make-admin you@example.com
```

Optional hardening: set `Admin:BootstrapToken` in `appsettings.json` (or the `Admin__BootstrapToken`
environment variable) to a secret string; then open `/account/bootstrap-admin/?token=that-secret`
instead. Leave it empty to allow the open bootstrap (only while no admin exists).

## Settings to change in `/admin/` after going live

- **Homepage content** (*الصفحة الرئيسية* in the admin menu): every heading and text, the hero picture (instead of
  the video), the offer banner and private-label pictures, which products appear in the bundles and products
  blocks, and which sections are shown. A reset button brings back the original homepage.
  The hero can show the original brand video, a video you upload (MP4 or WebM, up to 60 MB; best under 20 MB
  for phones) or a picture; the offer banner and the private-label photo each a picture or an uploaded video.
  The included `web.config` raises IIS's upload limit to 220 MB for this; if the hosting panel sets its own lower
  limit, raise it there too.
- **About and Contact pages** (same menu, *من نحن* and *تواصل معنا* tabs): all their texts. The contact tab also holds
  the store's phone, emails, address, map and social links; these change everywhere on the site (header, footer,
  WhatsApp button, emails) and only admins can edit them.
- **Header and footer** (*الهيدر والفوتر* tab): the top menu links, the footer text, its two link columns, the
  contact-column heading, the copyright line and the footer search box.
- **Shop and product pages** (*المتجر والمنتج* tab): the shop title, intro line and Google description, the
  "all" button, showing search, an optional notice strip above the products, the no-results box, and the wording
  shared by every product page (stock labels, cart button and note, three highlights, phone line, section titles,
  how many related products to show). Each product's own texts and photos are edited under *المنتجات*.
- **Cart and checkout** (*السلة والطلب* tab): the cart title, buttons, empty-cart box, an optional note under the
  checkout button and the coupon field toggle; the checkout title, step headings, payment-method wording, the
  confirm button and its note; and the thank-you message after an order. Delivery fees stay in *الإعدادات*.
- **Account and wishlist** (*الحساب والمفضلة* tab): the sign-in and sign-up headings, the account greeting and
  shop button, an optional notice at the top of the account page, the empty "my orders" and "my addresses" texts,
  and the wishlist title and empty-state text.

- **Delivery fees per governorate:** the current values are placeholders (Amman 2.00 JD, Zarqa / Balqa /
  Madaba 2.50 JD, others 3.00 JD).
- **Order notification email**, guest checkout and cash on delivery, under *Settings*.

## Email (optional, for order and password emails)

Put the SMTP server in `appsettings.json` (`Email:Host`, `Port`, `UserName`, `FromAddress`). Put the
password **only** in an environment variable, never in the file. In `web.config`, inside `<aspNetCore …>`:

```xml
<environmentVariables>
  <environmentVariable name="Email__Password" value="…" />
</environmentVariables>
```

Without email, orders still appear at `/admin/orders/`, and customers still see their orders in their account.

## Database: SQLite (default) or PostgreSQL

By default the site keeps everything in one file, `App_Data/store.db`; nothing to set up. To use PostgreSQL instead
(only if the hosting offers it), create an empty database and a user that owns it, then add to `web.config`:

```xml
<environmentVariable name="Database__Provider" value="Postgres" />
<environmentVariable name="ConnectionStrings__Postgres" value="Host=…;Port=5432;Database=…;Username=…;Password=…" />
```

The tables are created on the first start. To bring over the orders and customers of a site that already ran on
SQLite, run once from the site folder, with the same two variables set:
`dotnet BeirutLights.Web.dll copy-to-postgres`. It only reads `store.db`, checks every table afterwards, and
refuses to overwrite a PostgreSQL database that already has data (add `--replace` to overwrite on purpose).

The current `beirutlights-deploy.zip` is already set up this way for the hosted database (site4now), and the data
from the development machine has been copied into it, so the site starts with its products, accounts and orders.
That zip holds the database password in `web.config`: keep it private (it is git-ignored). After changing the
database password at the host, update `ConnectionStrings__Postgres` in the server's `web.config`.

## Updating the site later

Upload the new files over the old ones, but **never delete or replace the `App_Data` folder**.
It holds `store.db` (orders, customers, products), `keys` (if lost, everyone is signed out) and `uploads`.
Back it up regularly.
