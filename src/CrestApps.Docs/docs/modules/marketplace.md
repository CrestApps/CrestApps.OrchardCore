---
sidebar_label: Marketplace
title: Marketplace
description: "Sell vendors' products, keep a commission, hold earnings until orders are fulfilled, take back refunds and pay through Stripe Connect."
user_manual: user-manual/commerce/marketplace
---

| | |
| --- | --- |
| **Features** | `CrestApps.OrchardCore.Marketplace` (Marketplace), `CrestApps.OrchardCore.Marketplace.StripeConnect` (Marketplace payouts with Stripe Connect) |
| **Category** | Commerce |
| **Depends on** | Commerce, Orders; Stripe for the payouts feature |
| **Seams it fills** | `IOrderEventHandler` (Orders) |
| **Seams it adds** | `IVendorPayoutProvider` |

<YouTube video="marketplace-classifieds" title="Narrated video overview of the Marketplace and Classifieds modules" />

The **Marketplace** feature sells other sellers' products. A vendor is a seller with the people who run it. The attachable **Vendor** part (`VendorPart.VendorId`) says which vendor a product is sold for. Only a user with **Manage marketplace** changes it: the editor leaves it alone for anyone else, and `VendorPartHandler` refuses a change from a signed-in user without the permission through the content API, an import, a restored version or an AI tool too, also on a product whose type doesn't have the part. Each paid sale of a vendor's product earns the vendor its price after discounts, less the store's commission. What it earns is held until it's released, and then paid out. Admin screens are described in the [User Manual](../user-manual/commerce/marketplace.md). The **Marketplace sample** recipe adds a Vendor Product type, a vendor, and a mug sold for it.

## Records

Vendors, earnings and payouts live in the `Marketplace` collection:

- **`Vendor`** (`IVendorStore`): its name and email, the users who run it (`UserIds` and `UserNames`, indexed one row each by `VendorUserIndex`), its own `CommissionPercent` (`null` uses the store's), its `VendorStatus` (Active or Suspended), its country, and its Stripe account (`StripeAccountId`, `PayoutsEnabled`).
- **`VendorEarning`** (`IVendorEarningStore`): one per vendor line of a paid order, or per refund. It holds `Gross`, `Commission` and `Net`, its kind (Sale or Refund), its `VendorEarningStatus` (Held, Available or PaidOut), `HoldUntilUtc`, `AwaitsFulfillment` for goods, and the payout that paid it.
- **`VendorPayout`** (`IVendorPayoutStore`): an amount sent to a vendor for one order's earnings, with its status and the provider's reference.

`MarketplaceSettings` (**Settings** → **Commerce** → **Marketplace**, `ManageMarketplace`) holds the commission (10%), the days a sale is held (7), whether goods wait for fulfillment, whether payouts run by themselves, the payout provider when more than one is enabled, and the country a vendor's Stripe account is made in.

## The ledger

`MarketplaceLedger` does the arithmetic:

- **`GetLineGross`** is a line's total less its share of the order's discounts.
- **`Split`** rounds the commission to the cent and gives the vendor the rest.
- **`GetRefundShare`** is a vendor's share of a refund: the refund's lines when it names them, else its share of the order's total.

`MarketplaceService` keeps the books:

- **`RecordSaleAsync`** writes a held earning for each vendor line of a paid order. Recording an order twice writes nothing more.
- **`RecordRefundAsync`** writes a negative earning for the vendor's share, keyed by the refund, so it isn't taken twice.
- **`ReleaseDueAsync`** makes earnings available once their hold has ended and, for goods, their order is fulfilled. **`ReleaseOrderAsync`** releases an order's earnings early, such as when a service is delivered or a milestone is reached.
- **`PayOutAsync`** pays a vendor what's available, one payout per order, through the `IVendorPayoutProvider` named by `MarketplaceSettings.PayoutProvider`, or the only one enabled when none is named; with several enabled and none named it pays nothing. Each payout is a [disbursement](./banking.md#disbursements-and-direct-deposit) (payee kind `MarketplaceVendor`, source kind `MarketplaceOrder` with the order id, access scope the vendor): it is created with the payout's idempotency key, sent in a batch of its own through the provider and released at once, and the `VendorPayout` keeps the disbursement id and the transfer as its trace. Without the Disbursements feature nothing is paid and the vendor page says why. It refuses a suspended vendor or one whose payouts aren't set up, and runs one payout of a vendor at a time. Each payout's idempotency key comes from the vendor, the order and the earnings it pays (`MarketplaceLedger.GetPayoutKey`), and the payout is recorded as pending with it before its disbursement is sent, so a payout retried after its transfer went through but its save failed finds the same settled disbursement instead of paying twice. The day a disbursement is sent for is read for each payout, so a run that passes midnight pays them all, and one whose batch is refused has its disbursement canceled, so nothing is left to send beside the payout that replaces it. A payout whose disbursement failed bumps the earnings' `RefusedPayouts`, so the next try is a new request. A payout left pending is finished first, as it was recorded, by the provider it was recorded with. Only a failed disbursement proves no transfer was made: when Stripe Connect can't read the order's charge, or can't be asked whether it already made the transfer, it sends nothing and the batch stays open for the next run, while a reused key, a rate limit, a server error or a connection lost during the transfer itself leave the disbursement submitted. A submitted disbursement is looked up at the provider before the payout is given up on (`IVendorPayoutProvider.FindTransferAsync`; Stripe Connect lists the account's transfers and matches the payout's key, kept in the transfer's `payoutKey` metadata, and also asks before every transfer), because Stripe holds an idempotency key for 24 hours only. A transfer that isn't found proves nothing, since Stripe can still finish the first request while it recovers from an incident: the payout stays pending under its key, `VendorPayout.UnconfirmedSinceUtc` records when it was first not found, and each run asks again and records it paid as soon as the transfer appears. A disbursement settled without a trace number (by the "Settle Disbursement Batches" workflow or a staff click) is looked up the same way. After `MarketplaceService.UnconfirmedPayoutReviewAfter` (three days) the run's message asks staff to check the vendor's account at Stripe, and the vendor's admin page lists the payout under **Payouts to check** (`ListAwaitingReviewAsync`, which finds it by the ready earnings that name it, however many payouts were made since) with a **No transfer was made** button (`ConfirmNoTransferAsync`). It asks the provider once more, then closes the disbursement (failed, or returned when it was settled) and fails the payout, so the next run pays its earnings once under a new key. Nothing moves a payout to a new key on its own unless the provider refused it. What a refund took back after an order was paid out is carried against the vendor's next orders until one covers it. With automatic payouts on, `MarketplaceBackgroundTask` pays every vendor each hour, each in a scope of its own: an error while one is paid is logged and the others are still paid.

`MarketplaceOrderEventHandler` records sales when an order's money is in (`Order.IsPaymentCollected`: at checkout, or when the balance of an order paid later is paid, with the hold counted from then) and refunds when it's refunded. `MarketplaceBackgroundTask` releases what's due every hour, and pays out when automatic payouts are on.

## Stripe Connect

The **Marketplace payouts with Stripe Connect** feature (it depends on Disbursements) fills the payout seam. `IVendorPayoutProvider` is a Disbursements provider (`IDisbursementProvider`) that can pay a vendor, so payouts appear under **Banking** → **Disbursements** and **Disbursement batches**, in the Disbursements data set and in the Disbursement workflow events:

- `StripeConnectVendorService` makes an Express account for a vendor and an onboarding link. The vendor's page refreshes whether its details are submitted and transfers are active.
- `StripeConnectPayoutProvider` (provider and method `StripeConnect`, **Stripe Connect transfer**) creates a Transfer to the vendor's account for each disbursement of a batch, with the order's charge as its `SourceTransaction`, so the money moves when the charge's funds are available. A transfer that goes through settles the disbursement with the transfer id as its trace; one Stripe refuses fails it with Stripe's reason. The disbursement's idempotency key is the transfer's. Before sending, and when a payout's answer was lost, the provider looks for a transfer already made to the vendor's account and matches it on the disbursement in its metadata, not on its transfer group: Stripe gives a transfer funded by a charge the charge's group (`group_pi_...`), not the order number it asked for.

The store's Stripe account must have Connect turned on in the Stripe dashboard. Until it does, setting up a vendor's payouts says so and nothing is created.

## Pages

**Commerce** → **Vendors** (`ManageMarketplace`) lists vendors on the admin list. A vendor's page shows what it has earned (held, ready and paid out), its sales and its latest 100 payouts, **Release now** for an order, and **Pay out what's ready**. **Payouts** (`vendors/Payouts/{itemId}`, the `VendorPayouts` admin list, whose rows `VendorPayoutDisplayDriver` renders from `IVendorPayoutStore.PageByVendorAsync`) lists every payout, a page at a time. The storefront account's **Vendor** page (`account/vendor`, the `VendorDashboard` shape) shows the same to the people who run the vendor, with **Set up payouts** for Stripe.

## Recipes and deployment

The `Vendors` recipe step (`VendorsStep`) creates or updates vendors. A vendor is matched by its `ItemId`, then by its name, so running a recipe twice changes nothing. Its users are named by `UserNames`, which must exist on the site; their ids on the site are stored with the vendor. A vendor needs a name and a commission from 0 to 100 percent or none. The **Vendors** deployment step (`VendorsDeploymentStep`, *Commerce*) writes every vendor. A vendor's Stripe Connect account belongs to the site it was made on, so its account id, onboarding key and payout status are never exported or imported: an imported vendor sets up payouts again. Earnings and payouts stay on the site.

```json
{
  "name": "Vendors",
  "Vendors": [
    { "ItemId": "4vd00000000000000000000001", "Name": "Acme Crafts", "Email": "sales@acme.test", "UserNames": [ "acme" ], "CommissionPercent": 12.5, "Status": "Active", "Country": "US" }
  ]
}
```

## Report Builder data source

With **Data Pipelines Core** (`OrchardCore.DataPipelines.Core`) on, which the Report Builder needs, the Marketplace feature adds the **Marketplace** data source (`Marketplace`) to the Report Builder and to Orchard Core data pipelines. Its data sets need **Manage the marketplace** (`ManageMarketplace`), the permission of **Commerce** → **Vendors**. The Stripe Connect feature adds no data set. A vendor's Stripe account, the key used to make it, the provider's reference for a transfer and its error messages are never exposed.

The **Vendors** data set (`Vendors`) has one row per vendor, newest first by when it was added; it has no default date. Joins on the vendor ID and status filters are applied in the database, and simple groups and totals of the vendor ID and status are counted there too.

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Vendor ID | Identifies the vendor. |
| `Name` | Vendor | |
| `Email` | Email | |
| `Status` | Status | `Active` or `Suspended`. |
| `CommissionPercent` | Commission (%) | Empty when the vendor has the store's default. |
| `UserCount` | People | How many users run the vendor. |
| `UserNames` | Run by | Their usernames, separated by commas, as they were when added. |
| `CreatedUtc` | Added | |
| `ModifiedUtc` | Last changed | |
| `Country` | Country | The country its payout account is made in. |
| `HasPayoutAccount` | Has a payout account | |
| `PayoutsEnabled` | Payouts enabled | Whether its payout account is set up and can take transfers. |

The **Vendor earnings** data set (`VendorEarnings`) has one row per sale or refund of a vendor, newest first by when it was recorded, which is its default date. Date ranges on that date, joins on the earning, vendor and order IDs, and status filters are applied in the database, and simple groups and totals of those fields and of the hold date are counted there too. Money is in the order's currency, which the `Currency` field names; a refund's amounts are negative.

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Earning ID | Identifies the earning. |
| `VendorId` | Vendor ID | References `Marketplace` > `Vendors`. |
| `OrderId` | Order ID | References `Orders` > `Orders`. |
| `OrderNumber` | Order number | |
| `LineId` | Order line ID | References `Orders` > `OrderLines` > `LineId`. |
| `Title` | Item | |
| `Kind` | Kind | `Sale` or `Refund`. |
| `Status` | Status | `Held`, `Available` or `PaidOut`. |
| `AwaitsFulfillment` | Waits for fulfillment | |
| `PayoutId` | Payout ID | References `Marketplace` > `VendorPayouts`. |
| `Currency` | Currency | |
| `Gross` | Gross | What the buyer paid for the line after its share of the order's discounts. |
| `CommissionPercent` | Commission (%) | |
| `Commission` | Commission | |
| `Net` | Net | What the vendor gets: the gross less the commission. |
| `CreatedUtc` | Recorded | The default date. |
| `HoldUntilUtc` | Held until | |
| `ReleasedUtc` | Released | |

The **Vendor payouts** data set (`VendorPayouts`) has one row per payout, newest first by when it was made, which is its default date. Date ranges on that date and joins on the payout and vendor IDs are applied in the database, and simple groups and totals of those fields are counted there too.

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Payout ID | Identifies the payout. |
| `VendorId` | Vendor ID | References `Marketplace` > `Vendors`. |
| `OrderId` | Order ID | References `Orders` > `Orders`. |
| `OrderNumber` | Order number | |
| `Status` | Status | `Paid` or `Failed`. |
| `Currency` | Currency | |
| `Amount` | Amount | In the payout's currency. |
| `EarningCount` | Earnings paid | |
| `CreatedUtc` | Made | The default date. |
