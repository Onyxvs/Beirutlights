# Beirut Lights — أضواء بيروت

A cinematic, scroll-driven storefront for **Beirut Lights / أضواء بيروت**, the Jordanian maker of luxury paper
tissues, built with **ASP.NET Core MVC (.NET 10)** and Razor views.

The site is a presentation layer over the existing WooCommerce store at `beirutlights.com`. That store stays the
system of record:

- **Catalog:** products, prices (JOD), stock, images and categories are read live from the public WooCommerce
  Store API (`/wp-json/wc/store/v1`). No credentials are needed and nothing is hard-coded.
- **Commerce:** cart, checkout, payment, customer accounts and wishlist keep running on WooCommerce. Every
  "إضافة إلى السلة" button is a standard WooCommerce add-to-cart request (`/cart/?add-to-cart={id}&quantity={n}`).
- **Offline fallback:** if the store is unreachable, the site serves a bundled snapshot of the real catalog
  (`App_Data/catalog-*.json`, captured 2026-10-13) and retries the live API after a minute.

## Run it

```bash
dotnet run --project src/BeirutLights.Web --launch-profile http
```

Open <http://localhost:5202>. Run the tests (unit tests plus HTTP integration tests through the real MVC
pipeline):

```bash
dotnet test BeirutLights.slnx
```

## Configuration (`appsettings.json`)

| Section | Purpose |
|---|---|
| `Store:BaseUrl` | WooCommerce site used for the catalog API and for cart, checkout and account links. If this app takes over the `beirutlights.com` domain, move WordPress to a subdomain (for example `shop.beirutlights.com`) and set this value to it. |
| `Store:UseSnapshotOnly` | Serve only the bundled snapshot (tests, offline development). |
| `Store:CacheMinutes` | Cache lifetime for live catalog data (default 10). |
| `Brand:*` | Phone, emails, address and social links, taken from the live contact page. |
| `Analytics:FacebookPixelId` | The Meta Pixel already used by the live site. It is set for Production and blank in Development, so local testing doesn't send events. |

## Database

The store is moving off WooCommerce onto its own platform (plan and phases: [docs/platform-plan.md](docs/platform-plan.md)).
The catalog already lives in the store's own database:

- **Engine:** EF Core + SQLite, `App_Data/store.db` by default (`ConnectionStrings:Store`). Migrations apply at
  startup; the file is not committed.
- **PostgreSQL (optional):** set `Database:Provider` to `Postgres` and `ConnectionStrings:Postgres`. The model is
  the same; PostgreSQL has its own migrations in `Data/PostgresMigrations` (`PostgresStoreDbContext`, add new ones
  with `dotnet ef migrations add <Name> --context PostgresStoreDbContext --output-dir Data/PostgresMigrations`, and
  the SQLite ones with `--context StoreDbContext`). Locally, `docs/setup-postgres.ps1` creates the role and database
  and saves the connection string in user-secrets.
- **Move data SQLite → PostgreSQL:** `dotnet run --project src/BeirutLights.Web -- copy-to-postgres` copies every
  table (ids kept, sequences reset) and compares row counts; it refuses a non-empty target unless `--replace`.
  Tests always force SQLite.
- **First run:** an empty database is filled from WooCommerce (live Store API, or the bundled snapshot when offline).
  IDs and slugs are kept, so URLs and cart links don't change.
- **Re-sync from WooCommerce:** `dotnet run --project src/BeirutLights.Web -- import-catalog` (or
  `dotnet BeirutLights.Web.dll import-catalog` on a server). Products created only in the store database are kept.
- **Switch back:** `Store:Source = WooCommerce` reads the catalog live from WooCommerce as before.
- **Customer accounts:** `/account/` (ASP.NET Core Identity in the same database). Sign-in keys live in
  `App_Data/keys`; keep that folder (and `store.db`) when redeploying, or everyone is signed out.
- **Cart and checkout:** `/cart/`, `/checkout/`, `/orders/{number}/` (`Commerce:NativeCart`, on: this site
  replaces WooCommerce on beirutlights.com; new orders appear at `/admin/orders/`). Set it to `false` only to
  send buttons back to a live WooCommerce cart. Cash on delivery; guest checkout and delivery governorates are set under `Commerce:Checkout`. Delivery fees per governorate and the free-delivery threshold are in
  `Commerce:Shipping`; the current values are placeholders. Coupons live in the `Coupons` table (admin UI in phase 6).
- **Admin:** `/admin/`. First admin: sign up on the site (you choose the password), then open
  `/account/bootstrap-admin/` while signed in (works only while no admin exists yet; on a host with a
  shell you can instead run `dotnet BeirutLights.Web.dll make-admin you@example.com`). More staff are
  added on the admin's staff page. Set `Admin:BootstrapToken` to require `?token=…` for the bootstrap
  URL. Uploaded product images go to `App_Data/uploads` (`Storage:UploadsPath`) — keep it with `store.db`
  and `App_Data/keys` when redeploying. Never commit `App_Data/keys`: those keys sign every login.
- **Homepage content:** `/admin/homepage/` (admins and managers) edits the homepage texts, pictures, product picks
  and visible sections. Stored as one JSON row (`StoreSettings`, key `home`); uploaded pictures go to
  `App_Data/uploads/home`. Defaults are the original copy (`Services/HomeContent.cs`).
- **About / Contact pages:** `/admin/pages/about/` and `/admin/pages/contact/` (`Services/PageContent.cs`, keys
  `page:about`, `page:contact`). The store contact details (key `brand`, admins only) are layered over the `Brand`
  section of appsettings.json, so read `IOptionsSnapshot<BrandOptions>` (not `IOptions`) to see them.
- **Header menu / footer:** `/admin/pages/layout/` (`SiteChromeContent`, key `page:chrome`), read by `_Header` and
  `_Footer`. The current page is the menu link with the longest matching path (product pages fall back to `/shop/`).
- **Shop / product page wording:** `/admin/pages/shop/` (`ShopPageContent` and `ProductPageContent`, keys `page:shop`,
  `page:product`), passed to the views through `ViewData["ShopPage"]` / `ViewData["ProductPage"]`. Product and
  category data itself stays in the Products and Categories editors.
- **Cart / checkout wording:** `/admin/pages/cart/` (`CartPageContent` and `CheckoutPageContent`, keys `page:cart`,
  `page:checkout`), injected into the cart, checkout and order (thank-you) views. Field labels and validation
  messages stay in code.
- **Account / wishlist wording:** `/admin/pages/account/` (`AccountPageContent`, key `page:account`), injected into
  the login, register, account overview, orders, addresses and wishlist views and the account side menu.
- **Email:** set `Email:Host`, `Email:Port`, `Email:UserName` and `Email:FromAddress` in `appsettings.json`, and the
  password via the `Email__Password` environment variable (never in the file). Without a host, Development logs
  emails to the console and Production disables email features.
- **Schema changes:** `dotnet dotnet-ef migrations add <Name> --project src/BeirutLights.Web --output-dir Data/Migrations`.

## Structure

```
src/BeirutLights.Web
  Controllers/        Home (/, /about-us, /contact, /error), Shop (/shop, /product-category/{slug}), Product (/product/{slug})
  Services/           CatalogService (Store API + cache + snapshot), StoreApiMapper, StoreLinks (cart/checkout URLs),
                      SceneArt (which real products appear in which homepage scene), SiteUrls, ArabicText
  Views/Home/Index    The homepage: video hero + eight scenes
  Views/Shared        _Layout, _Header, _Footer, _ProductCard, _Icons
  wwwroot/css         lighting-base (design system), lighting-hero (scenes), lighting-animations (idle loops), lighting-responsive
  wwwroot/js          lighting-scroll (GSAP timelines), lighting-interactions (pointer depth), promo-video (hero video), site (header/nav/search/reveals), product
  wwwroot/lib/gsap    GSAP 3.13 + ScrollTrigger (vendored; free under the GSAP standard license)
  wwwroot/images      Optimised WebP packshots and environment photos, exported from the store's own media library
  wwwroot/video       The brand's promo video, re-encoded without audio (1080p / 720p / 480p MP4) + WebP posters
tests/BeirutLights.Web.Tests
```

URLs mirror the WordPress permalinks (`/shop/`, `/product/{slug}/`, `/product-category/{slug}/`, `/about-us/`,
`/contact/`, and `/?s=` search, which redirects to `/shop/?s=`), so existing links and indexed pages keep working.

## Homepage scenes

0. **Video hero:** the brand's promotional video (Master and فيروز packs) as the section background, with the
   headline, shop/discover buttons and a link to فيروز – 500, the catalog product it shows.
   - **Landscape screens:** full-bleed `object-fit: cover`, anchored to the left where the packs are, with a warm-white veil
     behind the copy on the right.
   - **Phones and portrait tablets:** a full-width 16:9 band under the header that fades into the section colour
     (a full-screen crop would hide the packs), with the copy overlapping its faded edge.
   - **Loading:** the poster `<img>` (the clip's last frame) is the first paint. `promo-video.js` requests the video
     only after the page `load` event: 480p on phones, 1080p above about 1500 device pixels, 720p otherwise.
   - **Playback:** muted, inline and looping, paused while off-screen or in a background tab, with a pause/play
     button. Nothing autoplays with reduced motion or Save-Data.
1. **Spotlight:** the blue ماستر 340 tissue pack with an architectural arch, paper-veil layers and cool light behind it.
2. **Close-up (pinned with the hero):** the camera moves in, the light swells, and four facts from the product's own
   store description appear around it, followed by the price and cart actions.
3. **Transformation (pinned):** بيروت → فريز → مونتروزا → مسايا. Each pack exits while the next rises in, and the
   ambient light changes colour to match its packaging.
4. **Dawn → categories:** the last product's lavender opens through pale pink and soft yellow into warm white, then the four real WooCommerce categories appear
   with parallax packshots.
5. **Featured products:** live catalog cards with name, price, stock, add-to-cart and details.
6. **Real spaces (pinned on desktop):** the store's own photography of the hanging tissue pack in a kitchen, office
   and bathroom, revealed one by one and linked to that product. Phones get a swipe carousel instead.
7. **Brand story:** about-page copy (mission, 20+ years of experience, private label, raw materials, certificates,
   shipping).
8. **Finale:** call to action, contact details and footer.

**Colour system:**

- **Look:** bright and airy. Pages sit on warm white (`#fffefc`) and soft ivory (`#fff8f1`), and each scene
  uses a light two-stop pastel wash (cyan, sky, turquoise, coral, pink, lavender, yellow). Text is deep
  blue-gray (`#263746`), with muted `#55667a` (≥ 4.8:1 on every wash). Turquoise marks actions:
  buttons are `#007c76` with white text (5.1:1); the brighter `#00afa5` is reserved for accents,
  because white on it is only 2.7:1. All tokens live in `:root` in `lighting-base.css`.
- **Palettes:** every scene has a palette keyed to the real packaging (Beirut blue, Freez red,
  Montrosa pink, Masaya violet, Master blue). Each is defined in `SceneArt` as a two-stop pastel background
  plus four mid-pastel glow colours. The video hero's second stop is the spotlight's first, so the two always join.
- **Rendering:** Razor writes each palette as CSS custom properties (`--b1 --b2 --c1…--c4`). A
  four-blob colour mesh and a paper-fibre texture render them.
- **Transitions:** scroll timelines tween the palette on each scene's stage, never on the element
  holding the inline values, so a breakpoint revert falls back cleanly to the server-rendered colours.
- **Floating packs:** real catalog packshots float around the hero and the finale at two depths. The
  far ones are pre-blurred WebP files, not a CSS blur filter.

**Motion architecture:**

- **Responsive timelines:** `gsap.matchMedia()` builds separate timelines for desktop, tablet and mobile, and reverts
  them completely (pins, inline styles, triggers) when the breakpoint or the reduced-motion setting changes.
- **Pointer vs scroll:** pointer movement writes only CSS custom properties on inner `.tilt` layers. Scroll timelines
  transform the outer wrappers, so the two never fight over the same transform.
- **Pinning:** there are three pins on desktop, two on tablet and one on mobile.
- **Reduced motion and no-JS:** both get a complete static layout with all content visible.

## Known limitations

- **No genuine 3D:** there are no 3D models or rendered image sequences. The depth effect comes from layered
  transparent packshots, CSS perspective and scroll-linked transforms, not a real 3D scene.
- **Remote product images:** catalog and product-page images are served from the WordPress media library as
  WordPress-generated PNG sizes, some around 0.5–1 MB. Converting them to WebP/AVIF on the WordPress side (or
  proxying them through this app) would cut product-page weight considerably. Those responses also set a Cloudflare
  `__cf_bm` cookie, which Lighthouse flags as a third-party cookie.
- **Arabic only:** the site is Arabic-only and right-to-left. The live site has an "English" switcher, but no English
  catalog data was available to build from.
- **Two published emails:** the live header uses `info@beirutlights.com` and the contact page
  `info@beirut-papertissues.com`. Both are shown; confirm which one is current.
