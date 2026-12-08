# Beirut Lights platform plan

Goal: replace WooCommerce with the store's own platform — catalog, customer accounts, cart, checkout,
payments and an admin dashboard — in this ASP.NET Core MVC application, without breaking the live
store while it is being built. WooCommerce stays live until the cutover in phase 8.

## Decisions

| Topic | Decision | Why |
|---|---|---|
| Database | EF Core + SQLite (`App_Data/store.db`, WAL mode) | One file to back up, no server to run, ample for this catalog and order volume. EF Core keeps a later move to SQL Server a provider + migration change. |
| IDs and URLs | Imported products and categories keep their WooCommerce IDs and slugs | Product URLs, search-engine links and WooCommerce cart links stay valid during the transition. |
| Accounts | ASP.NET Core Identity (tables already in the database) | Hashed passwords, lockout, roles; no third-party dependency. |
| First payment method | Cash on delivery | Real and needs no provider account. Card payments plug into a payment-provider interface once a gateway account (e.g. a Jordanian card acquirer) and its credentials exist. |
| Migration source | WooCommerce Store API (public) for the catalog | Orders and customers need WooCommerce REST API keys; imported in phase 8 if wanted. |

## Phases

1. **Database and catalog (done).** Store database with migrations; catalog importer
   (`dotnet BeirutLights.Web.dll import-catalog`); the site reads the catalog from the database
   (`Store:Source = Database`, `WooCommerce` switches back).
2. **Customer accounts (done).** `/account/`: register, sign in/out, profile (email change needs the current
   password), password change, forgot/reset password, saved Jordanian delivery addresses (12 governorates,
   one default). Lockout after 5 failed sign-ins, per-IP rate limit on the sign-in forms, antiforgery on every
   form, persistent data-protection keys. Password-reset emails are sent once `Email:Host` (SMTP) is set; until
   then the reset page points customers to WhatsApp/phone. Email confirmation is switched on at the same time.
3. **Cart (done).** `/cart/`: cart stored in the database (anonymous HttpOnly cookie, merged into the account on
   sign-in), live prices, quantity limits (stock, `Commerce:MaxQuantityPerLine`), withdrawn/out-of-stock handling,
   coupons (percent, fixed, free delivery; dates, usage limit, minimum order), delivery fee by governorate with an
   optional free-delivery threshold, header item count, abandoned guest carts deleted after 30 days.
   Behind `Commerce:NativeCart` (on in Development, **off in Production until phase 4 ships checkout**).
   Delivery fees are placeholders (`Commerce:Shipping`, labelled "تقديري") until the real ones are provided.
4. **Checkout and orders (done).** `/checkout/`: contact, saved or new delivery address (optionally saved to the
   account), cash on delivery, notes. Guests allowed (`Commerce:Checkout:AllowGuestCheckout`); delivery limited to
   `Commerce:Checkout:DeliveryGovernorates` (empty = all 12). At placement the cart is re-priced and the total the
   customer saw must still match (otherwise they confirm the new total); stock and coupon use are claimed with
   conditional updates in one transaction (no overselling); orders are placed one at a time. Orders snapshot
   customer, address, product names and prices; numbers are `BL-1xxxxx`. `/orders/{number}/` shows the order and
   its status to the signed-in owner or anyone with the private link (`?key=`). Confirmation emails go to the
   customer and `Commerce:Checkout:NotifyEmail` (default: the brand email) once SMTP is configured.
   **Before enabling `Commerce:NativeCart` in Production:** SMTP (so the store hears about orders) or the admin
   orders screen (phase 6) must exist, and real delivery fees must replace the placeholders.
5. **Customer dashboard (done).** `/account/orders/` (history; order page with status tracker and history,
   «اطلب مرة أخرى» refills the cart at today's prices, cancel while still pending → stock and coupon use returned),
   `/account/wishlist/` (heart buttons on product cards and pages; guests are sent to sign in), `/account/notifications/`
   (inbox with unread count; opening it marks messages read). `OrderService.ChangeStatusAsync` enforces the status
   flow (cancelled and delivered are final) and notifies the customer in the inbox and, once SMTP is set, by email —
   the admin (phase 6) uses the same method. Guest orders are not attached to accounts by email, because accounts
   don't verify email ownership yet.
6. **Admin dashboard (done).** `/admin/`, role-based: **Admin** (everything), **Manager** (catalog, orders,
   customers, coupons), **Support** (orders, customers). Dashboard (today / 30-day sales, average order, pending
   orders, 14-day chart, best sellers, low stock), orders (filter, search, status changes with customer note →
   customer notified, internal staff note, CSV), products (create/edit, prices, sale price, stock, categories, image
   upload with content check, quick stock edit, CSV), categories (no deleting non-empty ones), customers (orders,
   addresses, lock/unlock, CSV), coupons, settings (delivery fees per governorate, free-delivery threshold, estimate
   label, guest checkout, delivery governorates, cash on delivery, order-notification email, quantity limit — saved
   in the database over appsettings.json, applied from the next request), staff (grant/revoke by email; can't remove
   yourself or the last admin), audit log of every admin action. CSV exports are UTF-8 with BOM and neutralise
   spreadsheet formulas. First admin: sign up on the site, then `dotnet BeirutLights.Web.dll make-admin you@example.com`.
   Reviews management, promotions and banners move to phase 7 with the storefront features they manage.
7. **Storefront features.** Search suggestions, quick view, ratings and reviews, best sellers and new arrivals,
   recently viewed, newsletter (needs an email service), XML sitemap, robots.txt, product structured data.
8. **Cutover.** Import WooCommerce customers/orders if wanted, point the domain at this app, retire WooCommerce.

## Needed from the store owner (when each phase starts)

- Phase 2: an SMTP account (or email service API key) for account and order emails.
- Phase 4: delivery areas and fees, and whether cash on delivery is offered everywhere.
- Card payments: a payment gateway merchant account and its test credentials.
- Phase 7: brand partners to feature (if any), newsletter provider.
- Phase 8: WooCommerce REST API keys if customers and order history should be migrated.
