---
sidebar_label: Overview
sidebar_position: 13
title: Commerce
description: "How a purchase flows through checkout, payments, transactions, receipts, subscriptions, installment plans, coupons and taxes."
user_manual:
  - user-manual/commerce/index
---

The commerce modules let an Orchard Core site take money: sell one-time purchases and recurring plans, sell whole sites, set up payment plans, track what customers owe, and send receipts and invoices. They are separate modules with clear boundaries, so a site enables only what it needs.

For the admin screens, see the User Manual's [Commerce](../user-manual/commerce/index.md) section.

This video walks through the commerce modules, their screens, configuration and extension points:

<YouTube video="commerce" title="Narrated video overview of the CrestApps Commerce modules" />

## The modules

| Module | Feature | What it owns | Page |
| --- | --- | --- | --- |
| Commerce | Commerce | The **Commerce** admin menu, the shared admin list UI, and the default financial-document policy. Enabled by dependency only. | This page |
| Products | Products, Product Listing | The `ProductPart`, prices, the managed **Currencies** catalog, whether products are sold online or only listed, and front-end listing pages with filters, sorting and product pages. | [Products](products.md) |
| Checkout | Checkout | The checkout engine: sessions, steps, the durable payment and refund ledgers, coupons, and the public checkout. | [Checkout](checkout.md) |
| Stripe | Stripe | The Stripe payment provider: cards, saved cards, Apple Pay and Google Pay, Connect, webhooks. | [Payments](payments.md) |
| Pay Later | Pay Later | An offline "pay later" payment option that records the balance as a transaction. | [Pay Later](pay-later.md) |
| Inventory | Inventory | How many units of each product and variant are on hand, with a ledger of every change and a **Commerce** → **Inventory** screen. | [Inventory](inventory.md) |
| Shipping | Shipping | Shipping zones by country and region, their methods with flat, table and free rates, and product weights and shipping classes. | [Shipping](shipping.md) |
| Customers | Customers | A record for everyone who buys, a person or a business, with an account or as a guest, linked to their Orchard Core user. | [Customers](customers.md) |
| Transactions | Transactions, Transaction Reminders, Send Payment Receipts | The ledger of what customers owe and paid, reminders, receipts, invoices and pay links, and the **Payments** and **Refunds** consoles. | [Transactions](transactions.md) |
| Receipts | Receipts | The reusable printable receipt and its branding settings. | [Receipts](receipts.md) |
| Subscriptions | Subscriptions, Subscriptions - Sites, Subscriptions - Installment Plans | Recurring plans and their agreements, selling sites, and administrator-made payment plans. | [Subscriptions](subscriptions.md), [Installment Plans](installment-plans.md) |
| Taxation | Taxation, TaxJar | Tax categories, jurisdictions, rules and calculation, and TaxJar for sales tax. | [Taxation](taxation.md) |
| Marketing | Marketing | Customers' purchases, segments by them, and email campaigns to the customers who accept marketing, with an unsubscribe link. | [Marketing](marketing.md) |
| Accounts B2B | Accounts B2B | Accounts that buy as a business, with buyers, locations, payment terms on account, purchase order numbers, price lists, approvals and budgets, and OCI punchout. | [Accounts B2B](accounts-b2b.md) |
| Markets | Markets | Groups of countries with their own currency, exchange rate, rounding, language and tax treatment, a storefront market picker, and products not sold in a market. | [Markets](markets.md) |

## How a purchase flows

Every way of taking money goes through the same path, so there is one ledger to reconcile against the gateway:

1. **A seller starts a checkout.** A subscription plan, a site, an installment plan's down payment, or an outstanding transaction starts a checkout session through `ICheckoutEngine`. The session references what is being paid for (`ReferenceType` and `ReferenceId`).
2. **The buyer completes the steps.** The checkout collects what the steps need, prices the order (products, coupons, taxes), and opens the payment step.
3. **A payment provider takes the money.** The payment is begun through the provider (for example Stripe) and recorded as a durable payment attempt before anything else happens.
4. **The checkout settles.** A confirmed attempt completes the session, which applies the payment to its transaction (`ITransactionSettlementService`).
5. **Handlers react.** Checkout handlers (`CheckoutHandlerBase`) let the seller finish the purchase, for example Subscriptions activates or renews an agreement and queues a site. When the payment settles a transaction, `ITransactionPaymentHandler` tells every interested module once per payment: Installment Plans moves its schedule, and Send Payment Receipts numbers and sends the receipt.

Refunds follow the same pattern through the durable refund ledger, and `IPaymentRefundHandler` is raised once per refund, however it finished.

## Take payments for your own module

The payment modules aren't tied to subscriptions or installment plans. Any module can take a payment, and gets every payment provider, coupons, taxes, receipts, the durable ledger and refunds without writing payment code. There are two ways:

| You want to | Use | How |
| --- | --- | --- |
| Sell something in a checkout the buyer goes through now | `ICheckoutEngine` and an `ICheckoutHandler` | Start a checkout with a `ReferenceType` and `ReferenceId` for what is being bought, and redirect to the `CheckoutStep` route. Your handler adds the billing items when the checkout starts, and finishes the purchase in `CompletedAsync` once the payment is confirmed. See [Extending checkout](checkout.md#extending-checkout). |
| Bill a customer for an amount they pay later | A transaction | Create a transaction with your own source through `ITransactionManager`. The customer sees it in My Transactions, gets reminders and an invoice with a pay link, and pays it through the same checkout. React to the payment with `ITransactionPaymentHandler`. See [Registering a transaction source](transactions.md#registering-a-transaction-source). |

Subscriptions and Installment Plans are built exactly this way, so they are working examples of both.

## The Commerce Foundation and Commerce features

The Commerce module has two features. Neither is enabled directly: each is enabled when a module that depends on it is enabled.

| | Commerce Foundation | Commerce |
| --- | --- | --- |
| **Feature ID** | `CrestApps.OrchardCore.Commerce.Foundation` (`CommerceConstants.Features.Foundation`) | `CrestApps.OrchardCore.Commerce` (`CommerceConstants.Features.Area`) |
| **Category** | Commerce | Commerce |
| **Enabled** | By dependency only | By dependency only |
| **Depends on** | Nothing | Commerce Foundation |
| **What it gives** | What billing and the store share: the **Commerce** admin menu and its icon, the storefront account (**Account** in the user menu), the shared admin list UI, customers' access to their own admin pages, and personal data requests | The store layer: **Commerce** → **Set up your store** (the store's setup guide), its **Set up the store** permission and the roles it adds for a store's staff |
| **Turned on by** | Transactions, Taxation, Exchange Rates, Customers, so Invoicing and the rest of billing | The store modules: Products, Carts, Checkout, Orders, Shipping, Inventory and the others that sell |

So a site that only bills, with Invoicing and its features, has the Commerce menu and the account without the store's setup guide. A store has both. A site that had Commerce before keeps it, and Commerce Foundation is loaded with it as its dependency.

### Contributing to the Commerce menu

Commerce Foundation owns the top-level **Commerce** admin menu node, its identifier (`commerce`) and its icon, so the menu renders consistently whenever any commerce module is enabled. To add screens under it from another module:

1. Add a dependency on the `CrestApps.OrchardCore.Commerce.Foundation` feature in the module manifest, or on `CrestApps.OrchardCore.Commerce` if the module is part of a store.

   ```csharp
   [assembly: Feature(
       Id = "My.Module",
       Category = "Commerce",
       Dependencies =
       [
           CommerceConstants.Features.Foundation,
       ]
   )]
   ```

2. In an `AdminNavigationProvider`, add children under the existing `S["Commerce"]` node:

   ```csharp
   builder
       .Add(S["Commerce"], S["Commerce"].PrefixPosition(), commerce => commerce
           .AddClass("commerce")
           .Id("commerce")
           .Add(S["My Screen"], S["My Screen"].PrefixPosition(), item => item
               .Action("Index", "Admin", "My.Module")
               .Permission(MyPermissions.ManageThings)
               .LocalNav()
           )
       );
   ```

Keep `.AddClass("commerce").Id("commerce")` on the node: the icon is attached to that identifier, and a node without it would not merge with the others.

`CommerceConstants.Features.Foundation` and `CommerceConstants.Features.Area` are exposed by `CrestApps.OrchardCore.Abstractions`, which commerce modules already reference.

### Storefront account

The buyer's account is the [Users](users.md#my-account) module's **My account** feature, which the Commerce feature depends on: it serves `account` (route `CommerceAccount`, signed-in users only) and adds **Account** to Orchard Core's user menu, on the site's pages and in the admin, beside **Profile** and **Security** (`AccountUserMenuDisplayDriver`, the `UserMenuItems__CommerceAccount` shape). Commerce Foundation, which Billing turns on without the store, depends on it too. The names didn't change when it moved out of Commerce, and `CommerceConstants.Account` keeps them beside `UsersConstants.Account`. The account is the `commerce-account` navigation menu (`CommerceConstants.Account.MenuName`): each module adds its pages with a `NamedNavigationProvider` created for that name, and the `CommerceAccountNavigation` shape renders the menu beside each account page, marking the page whose link the current path starts with.

```csharp
public sealed class MyAccountMenu : INavigationProvider
{
    public ValueTask BuildNavigationAsync(string name, NavigationBuilder builder)
    {
        if (name == CommerceConstants.Account.MenuName)
        {
            builder.Add(S["Gift cards"], "60", item => item
                .Id("account-gift-cards")
                .AddClass("fa-solid fa-gift")
                .Action("Index", "AccountGiftCards", new { area = "My.Module" }));
        }

        return ValueTask.CompletedTask;
    }
}
```

An account page keeps its own breadcrumb and renders the `CommerceAccountPage` shape (`CommerceConstants.Account.PageShape`), which frames it: the `CommerceAccountNavigation` menu in the side column, then the page's heading and content. The shape takes these properties:

- `Title`: the page's heading. Without one, the page shows no heading, such as an order whose content has its own.
- `Content`: the page's content, a shape or HTML.
- `Actions`: optional HTML beside the heading, such as an **Add address** button.

```cshtml
<zone Name="Title">
    <breadcrumb name="AccountGiftCards" title="@T["Gift cards"]">
        <breadcrumb-item id="CommerceAccount" url="@Url.RouteUrl(CommerceConstants.Account.HomeRouteName)">@T["Your account"]</breadcrumb-item>
    </breadcrumb>
</zone>

@await DisplayAsync(await New.CommerceAccountPage(Title: T["Gift cards"], Content: Model))
```

A theme overrides `CommerceAccountPage.cshtml` to change the frame of every account page. Orders, Digital Downloads, Subscriptions, Transactions and Customers add **Orders**, **Downloads**, **Subscriptions**, **Balances and invoices**, **Addresses** and **Account details**. With Invoicing on, its **Invoices** takes the place of **Balances and invoices**, and links to the statement.

### The shared admin list UI

The commerce lists (installment plans, subscriptions, transactions, payments, refunds, coupons and others) share one layout: search in the action bar, filters in the list header, each row's details as badges, and Orchard Core's pager with a page size selector. A module's list can reuse the Resources module's **`crestapps-admin-list-filters` script** (earlier named `commerce-admin-list`, a name that still works): a `<select>` with the `data-commerce-list-filter` attribute submits its filter form when it changes, so header filters work without a button. Header selects use the HTML `form` attribute to post with the filter form outside the list. Require it with `<script asp-name="crestapps-admin-list-filters" at="Foot"></script>`.

The page size selector is Orchard Core's own `Pager_PageSizeSelector` shape. It appears when **Allow users to change the page size** is on in the pager settings.

Build the pager with `new Pager(pagerParameters, pagerOptions.Value)` and carry `pageSize` through the filter post, so the selected page size survives a filter change.

### Customer pages in the admin

Some admin pages are for customers rather than staff: **My plans**, **My sites**, **My transactions** and the printable invoices and receipts they link to. Customers who buy through the checkout have no admin access, so Orchard Core's admin filter would answer 403 on those pages.

A controller (or action) marked with `[CustomerAdminPage]` (`CrestApps.OrchardCore.Commerce.CustomerAdminPageAttribute`, in `CrestApps.OrchardCore.Abstractions`) can be opened by any signed-in user. Commerce Foundation's `CustomerAdminPageAuthorizationHandler` grants `AdminPermissions.AccessAdminPanel` for the request, but only while the endpoint carries the marker. The dashboard and every other admin page keep requiring the permission, and anonymous visitors are still sent to sign in.

The marker opens the page, not the data. Every marked action must check the customer's own permission, such as `ViewOwnTransactions` or `ManageOwnSubscriptions`, and return only that customer's records:

```csharp
[Admin("my-subscriptions/{action}/{itemId?}", "MySubscriptions{action}")]
[CustomerAdminPage]
public sealed class MySubscriptionsController : Controller
{
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, SubscriptionPermissions.ManageOwnSubscriptions))
        {
            return Forbid();
        }

        // Only the current user's subscriptions.
    }
}
```

### Financial document numbers

Receipts, invoices, credit notes and refund documents take their numbers from **`IFinancialDocumentNumberGenerator`** (`CrestApps.OrchardCore.Transactions.Abstractions`, namespace `CrestApps.OrchardCore.Transactions.FinancialDocuments`): it issues a `FinancialDocumentNumber` for a `FinancialDocumentNumberRequest` (a `FinancialDocumentKind` and an optional series). The Transactions feature registers `SequentialFinancialDocumentNumberGenerator`, an adapter over the shared number series (`INumberSeries`): each kind is a registered series (`FinancialDocumentSeries`: `Financial.Receipt`, `Financial.Invoice`, `Financial.CreditNote` and `Financial.RefundDocument`) with a format a site can change, by default `R-{seq}`, `INV-{seq}`, `CN-{seq}` and `RF-{seq}` from 1001. A series used for the first time carries on after the numbers the earlier generator issued, so no number repeats.

The series takes its next number under a lock held until the caller's unit of work is saved, so two nodes or two requests never issue the same number. A number taken by work that then fails is not saved, so the next issuer gets it and the series has no gaps. Invoicing passes over an invoice or credit note number a document imported from another site already holds (see [Invoicing](invoicing.md#recipes-and-deployment)).

Before this release an `IFinancialDocumentPolicy` seam with a receipts-only default was registered but never asked; it is removed.

### Personal data requests

Access and erasure requests (GDPR, CCPA) need everything commerce keeps about one person, from every module that keeps some. Commerce Foundation registers **`ICommercePersonalDataService`** (`CrestApps.OrchardCore.Customers.Abstractions`, namespace `CrestApps.OrchardCore.Customers.PersonalData`), which composes what the enabled modules contribute:

```csharp
public interface ICommercePersonalDataService
{
    Task<CommercePersonalDataExport> ExportAsync(CustomerOwner owner, string email, CancellationToken cancellationToken = default);

    Task<CommercePersonalDataAnonymizeResult> AnonymizeAsync(CustomerOwner owner, string email, string replacementText, CancellationToken cancellationToken = default);
}
```

The person is named by their owner (`CustomerOwner.ForUser(userId)`, or `CustomerOwner.ForGuest(guestOwnerId)` for a guest id an application derives itself), by their email, or by both; one of the two is required. The email is matched without case sensitivity.

- **`ExportAsync`** returns a `CommercePersonalDataExport` with typed records: `Transactions` (with the invoice number and the receipt numbers of their payments), `Payments`, `Refunds`, `InstallmentPlans`, `Subscriptions`, `CheckoutSessions` (with the contact, IP address, user agent and saved steps), `CouponRedemptions` and `ProviderCustomers`, plus `Warnings` for anything that could not be read.
- **`AnonymizeAsync`** removes names, emails, phone numbers, addresses (all but the billing country and region), IP addresses, user agents, saved checkout steps, internal plan notes and card descriptions, and replaces the person's emails and names wherever they appear in titles, history messages and failure or refund reasons. A removed name becomes `replacementText`, or is cleared when it is `null`. Amounts, dates, statuses, invoice and receipt numbers and the payment provider's references stay, because the business must keep them, so ledger totals do not change and an open plan or subscription can still be collected. It returns a `CommercePersonalDataAnonymizeResult` with how many records of each kind changed and any `Warnings`.

Commerce Foundation also registers `CommercePersonalDataContributor`, which brings this service into the site-wide [personal-data service](personal-data.md) (`IPersonalDataService`), so a privacy request reaches commerce together with the CRM, Workforce, Scheduling and the other modules. The Customers feature uses that service from its own privacy actions: `PersonalDataCustomerPrivacyHandler` is an `ICustomerPrivacyHandler`, so erasing a customer anonymizes their data in every module and exporting a customer adds a `personalData` section to the download. See [Customers: Privacy](customers.md#privacy).

#### How a request finds the person

Each module contributes through **`ICommercePersonalDataContributor`**, registered in the startup of the feature that owns the records, so a feature that is not enabled is skipped:

| Member | Called |
| --- | --- |
| `IdentifyAsync(CommercePersonalDataSubject subject)` | In rounds, before anything is exported or changed. A contributor adds what its records reveal: guest owners, checkout sessions, names and payment-provider customers. The rounds stop when one adds nothing (at most five). |
| `ExportAsync(CommercePersonalDataExportContext context)` | Adds the module's records to `context.Export`. |
| `AnonymizeAsync(CommercePersonalDataAnonymizeContext context)` | Changes the module's records and counts them on `context.Result`. `context.ReplaceName(name)` and `context.Scrub(text)` apply the replacement text. |

Identification comes first because a guest checkout is owned by an id derived from its session: one person who checked out three times as a guest has three guest owners, and only their email ties them together. Anonymizing in the same pass would remove the very email the next module looks for. A user is never added as an owner because their checkout carries the person's email, and an email found on a record is not followed, so buying for someone else never sweeps up the other person's records.

| Feature | Contributor | What it adds |
| --- | --- | --- |
| Checkout | `CheckoutPersonalDataContributor` | Finds checkout sessions by owner and email (`ICheckoutSessionStore.GetByCustomerAsync`), adds a guest owner per guest session, exports the sessions and the payments and refunds taken in them, and anonymizes the sessions with `CheckoutSession.Anonymize`: owner, contact, IP address, user agent and saved steps, then the person's details anywhere else in the session's property bag. The modification time is left alone, so the abandoned-checkout sweep is unaffected. |
| Checkout | `CouponPersonalDataContributor` | A coupon keeps only a count, so a redemption is a coupon discount line of a completed checkout's invoice. Exports those and scrubs them. |
| Transactions | `TransactionPersonalDataContributor` | Transactions of every owner of the person: the guest contact, the auto-collection card description (exported only when the card is the person's or they manage the payer's billing), and the person's details in the title and history. Adds the creating and online-settling checkouts. |
| Transactions (with Checkout) | `TransactionSettlementPersonalDataContributor` | Adds every checkout that paid toward the person's transactions, so a balance paid over several pay links is covered. |
| Subscriptions | `SubscriptionPersonalDataContributor` | Subscriptions of every owner: the guest contact, and the person's details in the title, cancellation reason and history. Adds the provider customer each one bills. |
| Subscriptions - Installment Plans | `InstallmentPlanPersonalDataContributor` | Plans by owner and by the email recorded on the plan: the customer's name and email, the note, the saved card's brand, last four digits and expiry (exported only when the card is the person's or they manage the payer's billing), and the person's details in the title, history and failure messages. Adds the plan's checkouts and the provider customer of its saved card. |
| Stripe | `StripePersonalDataContributor` | The Stripe customers of the person's subscriptions and plans, and the customers the store's checkout created for their email (marked with `checkout_session_id` in their metadata; a customer another system created in the same account is left alone). The customer of an account the person is the billing contact of is left alone too, and erasing adds a warning that names it, because it still has their e-mail address: replace the contact in Stripe. Redaction calls the Stripe customer update API: the name becomes the replacement text and the email and phone are removed. The customer, its payment methods and its history stay at Stripe. Nothing is called when Stripe has no secret key, and a Stripe failure becomes a warning rather than stopping the request. |
| Fundraising | `DonationPersonalDataContributor` | Donations by the donor's account. Adds the donor's name and email; anonymizing replaces the name, removes the email and scrubs the tribute. Amounts and receipt numbers stay. |
| Memberships | `MembershipPersonalDataContributor` | Memberships by the member's account; anonymizing replaces the user name the membership copied and scrubs its end reason. |
| Marketplace | `VendorPersonalDataContributor` | The vendors the person runs; anonymizing takes their user and user name off the vendor and removes the vendor's email when it is the person's. The vendor, its sales and payouts stay. |
| Reviews | `ReviewPersonalDataContributor` | Reviews by the reviewer's account. Adds the author name; anonymizing replaces it and scrubs the title and body. The rating stays. |

These modules have no typed list on the export, so they add `CommercePersonalDataRecord` entries (kind, ID, time and named values) to `CommercePersonalDataExport.Records`, and count what they anonymize with `context.Result.Count(kind)` into `CommercePersonalDataAnonymizeResult.Records`. A new module uses the same two, rather than a new typed list.

To take part from a new module, implement the site-wide `IPersonalDataContributor` and register it with `services.AddPersonalDataContributor<MyContributor>()`; see [Personal Data](personal-data.md). Implement `ICommercePersonalDataContributor` only when your records need the commerce subject (guest owners, checkout sessions or payment-provider customers): register it with `services.AddScoped<ICommercePersonalDataContributor, MyContributor>()` in your feature's startup, and keep `IdentifyAsync` safe to call more than once. Records owned by a guest id that is not a checkout session (for example one your application derives from an email) are found when the caller passes that owner; the shipped modules cannot find them by email alone.

### Architectural boundary

Commerce is a composition shell, not a domain:

- It defines no persistence: no YesSql indexes, index providers, data migrations or stores.
- It owns none of the order, payment, tax, receipt or report data models. Those belong to their domain modules.
- Reusable domain commands live in their owning module; Commerce only composes them.

## Store profile

| | |
| --- | --- |
| **Feature Name** | Store Profile |
| **Feature ID** | `CrestApps.OrchardCore.Commerce.StoreProfile` (`CommerceConstants.Features.StoreProfile`) |
| **Category** | Commerce |
| **Depends on** | Commerce, Addresses |

**Settings** → **Commerce** → **Store** (`Admin/Settings/store-profile`, the **Manage the store profile** permission, granted to administrators and store managers; module `CrestApps.OrchardCore.Commerce.StoreProfile`) keeps who the store is in one place: its name (the site's name when empty), logo, tax ID, e-mail, phone (kept in E.164 form when it parses) and address (the Addresses module's editor, laid out for the address's country). The settings are `StoreProfileSettings` (Commerce.Abstractions, namespace `CrestApps.OrchardCore.Commerce.Stores`), exported by the **Store profile** deployment step and imported by Orchard Core's Settings recipe step. The online store recipe enables the feature.

The **Website and policies** card keeps the store's `Website` (when it isn't this site) and its policy links in `StoreProfileSettings.Policies` (`StorePolicyLinks`): `TermsOfService`, `PrivacyPolicy`, `ReturnPolicy`, `ShippingPolicy`, `Faq`, `Contact` and `About`. Each is a full `http` or `https` address or a path on this site, such as `/terms`; a path is made absolute with the site's base URL where it leaves the site. The [product feeds](products.md#feed-items-for-ai-agents) give the seller's website and the terms, privacy and return links to Google and the AI agent feeds, and [Agentic Commerce](agentic-commerce.md) sends every link that is set to agents with each checkout (`links`). Google and OpenAI ask for the terms of service and the privacy policy before agents may check out.

```json
{
  "name": "Settings",
  "StoreProfileSettings": {
    "Name": "Contoso",
    "Website": "https://contoso.com",
    "Policies": {
      "TermsOfService": "/terms",
      "PrivacyPolicy": "/privacy",
      "ReturnPolicy": "/returns",
      "ShippingPolicy": "/shipping",
      "Faq": "/faq",
      "Contact": "/contact",
      "About": "/about"
    }
  }
}
```

Other settings fall back to the profile when they're empty, and keep winning when they're set:

| Setting | Falls back to |
| --- | --- |
| Receipts: business name, logo, address, contact e-mail and phone | The profile's name, logo, address (on one line, as its country writes it), e-mail and phone |
| Shipping: ship-from address (carrier rates and labels) | The profile's address |
| Taxation: tax origin (checkout taxes and the VAT OSS report) | The profile's address |

The fallback reads the settings themselves (`ISiteService.GetStoreProfileAsync()`), so it works whether or not the Store Profile feature is on. `IStoreLocationService` (Commerce.Core, registered with `services.AddStoreLocations()`) returns the profile (`GetProfileAsync`, with the name falling back to the site's name), the store's address (`GetAddressAsync`, `GetAddressTextAsync`) and every place the store works from (`ListLocationsAsync`): its own address as `store`, then the `NamedAddress`es (Addresses.Abstractions) each `IStoreLocationSource` adds. Inventory stock locations, Shipping pickup locations and point of sale registers keep their own location records for now; each can add its places with an `IStoreLocationSource`.

## Theming the storefront

Every storefront page renders through a named shape, so a theme changes any of them with a Razor (`.cshtml`) or Liquid (`.liquid`) template of that name in its `Views` folder, or from the admin with Orchard Core's **Templates** feature, without replacing a controller view. The controller views are thin frames: the breadcrumb, the page heading and, on account pages, the account menu, around the page's shape. A test fails the build when a storefront controller renders a page outside a shape.

| Page | Shapes |
| --- | --- |
| Listings and product pages | The listing and card shapes in [Products](products.md#theming); on a product's actions, `AddToCart`, `GroupedProducts`, `ExternalProductAction` and `ProductCompareToggle`; on its page, `ProductBundleContents`, `ProductUpsells`, `ProductRelated` and `ProductRecentlyViewed`; card strips, `ProductCardStrip` |
| Comparison | `ProductCompare` |
| Cart | `Cart`, `MiniCart`, `CartRecommendations`; `CartCheckoutRefused` around the cart when a checkout is over the [limit](commerce-rate-limits.md#attempt-policies) |
| Checkout | `CheckoutFlow` and each step's editor, such as `CheckoutCoupon` and `CheckoutOrderBump`; `CheckoutThankYou` and `OrderConfirmation` on the confirmation, with `OrderConfirmationOffers`; `CheckoutEnded` |
| Account | `AccountOverview`, `AccountDetails`, `AccountAddresses`, `AccountAddressEdit`, `AccountOrders`, `AccountOrder`, `AccountDownloads`, `AccountPaymentMethods`, `AccountSubscriptions`, `AccountTransactions` |
| Guests and links | `OrderLookup`, `OrderLookupSent`, `GuestOrder`, `GuestOrderInvalid`, `OrderPayRefused`, `BookingWaitlistRefused`, `DownloadPage`, `TransactionPay`, `TransactionPayInvalid`, `SubscriptionUnavailable` |

The emails (order confirmations, abandoned checkout and shipment emails) are written by the modules and aren't templates yet.

## Related

- [Checkout](checkout.md), [Payments](payments.md) and [Pay Later](pay-later.md): taking money.
- [Transactions](transactions.md) and [Receipts](receipts.md): recording it, and telling the customer.
- [Subscriptions](subscriptions.md) and [Installment Plans](installment-plans.md): what is sold.
- [Products](products.md) and [Taxation](taxation.md): prices, currencies and taxes.
