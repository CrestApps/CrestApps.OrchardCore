---
sidebar_label: Accounts B2B
title: Accounts B2B
description: "Accounts that buy as a business: buyers, roles, locations, payment terms, quotes, price lists, approvals, budgets and OCI punchout."
user_manual: user-manual/commerce/b2b-accounts
---

| | |
| --- | --- |
| **Feature** | `CrestApps.OrchardCore.Accounts.B2B` (Accounts B2B) |
| **Category** | Commerce |
| **Depends on** | [Accounts](accounts.md) with Account Members and Account Locations, Commerce, Orders (`CrestApps.OrchardCore.Orders`), Transactions |
| **Seams it fills** | `ICheckoutTenderProvider`, `ICheckoutHandler`, `ICheckoutPaymentGate` (Checkout), `IOrderEventHandler` (Orders), `IBuyerPriceProvider` (Products), `ICartActionProvider` (Carts) |

The **Accounts B2B** feature sells to businesses. The business is an [account](accounts.md), the same `Account` content item the CRM and Field Service use; the feature adds `B2BAccountPart` to it. An account that buys as a business has buyers, some of them admins (the account's [members](accounts.md#account-members)), the places it ships to (its [locations](accounts.md#account-locations)), the terms it pays on, a price list, limits and a monthly budget that send orders for approval, and a punchout key for its procurement system. The admin screens are described in the [User Manual](../user-manual/commerce/b2b-accounts.md).

<YouTube video="b2b-accounts" title="Video overview of business accounts: turning on business buying, payment terms, the buyer's checkout and what the account owes" />

One business order from approval to payment on account:

<YouTube video="company-approvals" title="Video of one business order: asking for approval, approving it, paying on account" />

## Model

The feature's migration defines `B2BAccountPart` and adds it to the `Account` type at position 10. Another account type can be given the part by hand.

| `B2BAccountPart` | |
| --- | --- |
| `Enabled` | Whether the account buys as a business. While it is off, its buyers buy for themselves. |
| `TaxId`, `BillingEmail` | The tax number prints on its invoices, and reaches checkout tax: `B2BCheckoutTaxProfileHandler` taxes a buyer who buys for the account as a business (`CustomerTaxType.B2B`), with this number as its tax and VAT number. A sale at a register is not taxed as the cashier's account. The exemption and certificates on the buyer's customer record still apply. |
| `OrderLimits` | `BuyerOrderLimit`: `UserId`, `Limit` (store currency), for the buyers that have one. A limit for a user who is no longer a member is ignored. |
| `Terms` | `AccountTerms`: `NetDays`, `DepositPercent`, `CreditLimit`, `RequirePurchaseOrder`. `OffersTerms` is true when `NetDays` is set. |
| `PriceListId` | The `PriceList` its buyers pay, or none. |
| `MonthlyBudget` | What its buyers may order in a calendar month, in the store's currency, or none. |
| `Punchout` | `AccountPunchout`: `Enabled`, `UserId` (the buyer the procurement system shops as), `KeyHash` (SHA-256 of the key, hex), `KeyCreatedUtc`, `AllowLinkSignIn` (OCI link mode, off by default). |

The account's name is its title. `B2BAccount` reads an account content item together with its part: `AccountId` (the content item id), `Name`, `IsEnabled` (the part is on and the version is published) and the part's values, plus:

- `Buyers`: an `AccountBuyer` for each of the account's members, with their `Role` (`AccountMemberRole.Member` or `Admin`), their `OrderLimit` and their `ContactContentItemId`. Buyers are read, never stored: add or remove a buyer by adding or removing the member.
- `Locations`: the account's `AccountLocation`s. With Shipping on, `AccountLocationsShippingAddressSource` (an `IShippingAddressSource`) offers them on the Shipping step of a buyer's checkout while the account buys as a business, labelled with the account's name; a buyer without a default address of their own starts with the first one.

### Indexes

| Index | Columns | |
| --- | --- | --- |
| `B2BAccountIndex` | `ContentItemId`, `Enabled`, `PriceListId`, `Published`, `Latest` | One row per version of an account with the part. Backs the `b2b:` content list term, the price list lookup and the report data sets. |

`IB2BAccountStore.FindByBuyerAsync(userId)` finds the published account a user buys for through `IAccountMemberService`. `B2BAccountService.GetCurrentAsync()` returns the signed-in user's enabled account and buyer, cached for the request.

### Buyers and contacts

A buyer is linked to the account's contact with their email by the Account Members feature, when the account is saved (see [Account members](accounts.md#account-members)).

### Billing profile

The feature registers `B2BAccountBillingProfileSource`, a source of the `Account` party kind's [billing profile](parties.md#billing-a-party). It runs after the Accounts source, which gave the account's name and billing location, and adds:

- `TaxId`: the account's tax or VAT number, trimmed. A document billed to the account, and the [tax profile of the account](taxation.md#tax-profile-of-a-party), take it.
- `BillingEmail`: the contact's e-mail when the account has none yet, else an address in `CopyTo`, so invoices reach it besides the contact.
- While the account buys as a business: `NetDays` from `Terms.NetDays` when it offers terms, and `CreditLimit` from `Terms.CreditLimit`.

`B2BCheckoutTaxProfileHandler` puts the account's tax number on a buyer's checkout with `CustomerTaxProfile.SetTaxNumber`, the same rule the tax profile of an account party uses.

## Payment terms and the Business account step

`B2BAccountService.GetForOrderAsync(order, payerId)` is the one place that finds the account an order belongs to and the buyer whose limits it has: the account of `Order.AccountId`, else the one `Order.UserId` buys for, and only for an order with neither the payer's, which then has the order only while its buyer pays it (`Order.PayersAccount`): when someone else pays it instead, it leaves the account before anything hears that it is paid (`IsPaidByAnother`), an approval that account was asked for keeps nobody else from paying it (`GetOwnApproval`), its own buyer sees nothing of that account, and an admin who rejects it doesn't cancel it when the store sent it to them. A draft order staff give to another user gets that user's account, without an approval it had (`IOrderEventHandler.UserChangedAsync`). An order of an account that no longer buys as a business has none. The limits are those of the buyer who placed the order, whoever pays it, and an admin of the account who pays it needs no approval. The checkout step and the payment gate both ask it, through `B2BCheckoutStepService`. A sale at a register is the store's and has no account.

`B2BCheckoutHandler` adds a `business` step (order 3, after contact and shipping) to the checkout of an account's order. `B2BCheckoutStepService.SaveAsync(session, purchaseOrderNumber, requestApproval)` checks the number (required when `RequirePurchaseOrder`, 64 characters at most), puts it and the `AccountId` on the order, and saves the step. An order that already has a purchase order number, such as a quote asked for with one, starts with the step done, and so does a checkout whose payer isn't one of the account's buyers, such as a guest with the order's pay link (`IsPaidByABuyer`). That payer can give a purchase order number when the order has none, and never changes one they didn't give, isn't told the account's limits or what it spent (only the buyer whose limits the order has is), and can ask for approval there, unless the account approved the order already: for another total, one of its buyers asks. The step and the completed checkout write to an open order only, and the completed checkout also to the order it paid itself. A checkout opened for nobody, such as one a shopping agent started, gets the step once a buyer who is signed in takes it over (`InitializingAsync`), unless a payment of it may still go through; and the payment gate adds the step, already done, to an open checkout that lacks it when it refuses a payment, because the order needs an approval or its buyer hasn't given the purchase order number the account requires. A payment of a checkout whose step isn't filled in is refused, since the checkout couldn't complete without it: opened again, it has the step (from the API, save it with `PUT checkout/{id}/business` first).

`AccountTermsTenderProvider` (`ICheckoutTenderProvider`, key `account-terms`) puts what the deposit doesn't cover on the account's terms: `GrandTotal × (100 − DepositPercent) / 100`, capped by what's left of the credit limit, in the store's currency only, never for a register sale or an order of another account. The tender reference is `"{accountId}:{sessionId}"`. The amount becomes a transaction due in `NetDays`, with source `account-terms`, owned by the buyer, and with the account as its parent reference (`ParentReferenceType` `Account`, `ParentReferenceId` the account's id) and as its payer (`DeferredBalanceDebit.Payer`, `PayerKind` `Account`), so the account's admins see and pay it on **My transactions** while the buyer who ordered sees it as their own. `AccountTermsService.ListInvoicesAsync` returns an account's invoices from that reference, and `GetOwedAsync` sums what is outstanding on them, so what an account owes doesn't change when a buyer leaves.

`Order.AccountId` (indexed as `OrderIndex.AccountId`, queried with `OrderQuery.AccountId`) is the account an order was placed for.

## The account page

The feature adds two tabs to an [account's page](accounts.md#the-account-page) while the account buys as a business,
for users with `ManageB2BAccounts`:

- **Business** (shown as **Business buying**): its terms, credit limit and budget, what it owes, and its buyers with their roles and contacts.
- What the account bought on its terms is owed as transactions billed to it (its admins see and pay them on **My transactions**); its invoices are in the **Invoices** section, from [Invoicing](invoicing.md#customer-pages-and-the-account-page). Accounts B2B no longer lists them there.

Its orders are in the **Orders** tab, from the Orders module. On the editor, the B2B settings are in a **Business** tab.

## Quotes

Quotes are an Orders feature (see [Carts and Orders](carts-and-orders.md#quotes)); an account buyer's quote carries their purchase order number, and the order its account.

## Price lists

<YouTube video="accounts-b2b-administration" title="Video of searching, editing and deleting price lists" start={214} end={249} />

<YouTube video="b2b-price-lists-approvals-quotes" title="Video of adding a price list with its prices and attaching it to an account" start={87} end={156} />

`PriceList`: `Name`, `PercentOff` (0 to 100, or none), `Currency` (the store's when saved) and `Entries` (`PriceListEntry`: `Sku`, `UnitPrice`), in the `PriceLists` YesSql collection, indexed by `PriceListIndex` (`Name`) through `IPriceListStore`.

Products.Core has the seam:

```csharp
public interface IBuyerPriceProvider
{
    ValueTask<decimal?> GetUnitPriceAsync(BuyerPriceContext context, CancellationToken cancellationToken = default);
}

public sealed record BuyerPriceContext(ContentItem ContentItem, string VariantId, string Sku, decimal UnitPrice, string Currency, int Quantity);
```

`DefaultPriceResolver` asks every provider for a one-time price after converting it to the requested currency, and charges the lowest one below the store's. Volume and role discounts don't come off a buyer's price, and recurring prices and custom amounts are left alone.

`B2BPriceProvider` answers for the signed-in buyer's account: the entry for the product's or variant's SKU (case-insensitive), converted by `IShopperCurrency` when the buyer shops in another currency (and skipped when it can't be), or else `PercentOff` off the price, rounded to the currency. The admin's **Prices by SKU** box reads a SKU and a price on each line, apart by a comma, semicolon or tab (a decimal comma after a semicolon or tab), at most 5,000 lines; a later line for a SKU replaces an earlier one. Deleting a price list clears it from every account on it.

## Approvals and budgets

`B2BApprovalService.GetReasonAsync(account, buyer, total, currency)` returns why an order needs approval, or `null`:

- an account admin never needs it;
- a buyer's order over their `OrderLimit`;
- an order that takes what the account spent or committed this calendar month past `MonthlyBudget`;
- an order in a currency that can't be converted into the store's, when the buyer has an `OrderLimit` or the account a `MonthlyBudget`;
- any order for an account with a `MonthlyBudget` while part of what it spent this month is in such a currency.

Limits and budgets are in the store's currency (`CheckoutSettings.Currency`), and orders in others are converted with `IShopperCurrency` (the Markets feature has the rates). An amount that can't be converted is never compared or added up with the others: `GetSpentThisMonthAsync` returns a `B2BMonthSpending`, with `Amount` in the store's currency and `NotConverted`, the rest for each currency.

`GetSpentThisMonthAsync` counts, for the calendar month in UTC, the account's orders `Paid` this month (their total, by `OrderIndex.PaidUtc`), asked to be approved this month and waiting or approved but not paid (`Approval.Amount`, by `Approval.RequestedUtc`), or whose payment began this month (`Order.BudgetHold`, Orders.Core `OrderBudgetHold`: `Amount`, `Currency`, `CheckoutSessionId`, by `HeldUtc`, while that checkout hasn't ended). An order counts in the month it was paid, asked for or held, not the month it was made, so a checkout opened on a month's last day and paid after midnight counts in the new month. Both are read in the database: paid orders by `OrderIndex.PaidUtc`, and unpaid ones by `OrderIndex.BudgetCommittedUtc` (the later of when the approval was asked for and when the hold was made), so a check reads only this month's orders, and all of them. An order indexed before the orders migration added `PaidUtc` counts by when it was made until it is saved again; the migration that added `BudgetCommittedUtc` indexes the unpaid orders again once the site has started. A `Canceled` order counts for two things. One paid this month counts for what the store kept: its total less `RefundedAmount`, less what was still owed, waived or written off on the order's transactions of what was put on the account's terms or promised for later, and less a payment the bank returned that wasn't made again. One that wasn't paid counts for its `BudgetHold` while the payment that made it may still take the money (`ILiveCheckoutLookup.MayStillTakeMoneyAsync`, the rule of `ICheckoutPaymentHoldService`), since that payment still pays an order that a newer one of the same cart replaced; a declined payment holds nothing, and an order the store, its buyer or its approver ended (`OrderPayability.IsClosed`) doesn't count. The order being checked is left out. A `Draft` or `AwaitingPayment` order with none of these is an open checkout that committed nothing, and `AbandonedOrderSweeper` cancels it.

`Order.Approval` (Orders.Core `OrderApproval`) records it: `Status` (`Pending`, `Approved`, `Rejected`), `Reason`, `Amount` and `Currency` (the total asked about), `RequestedUtc`, `RequestedBy`, `DecidedUtc`, `DecidedBy`, `Note`. `HidesReasonFromBuyer` is set when the order's buyer isn't one of the account's: their order page and `me/orders/{orderId}` then leave the reason out. `Covers(total, currency)` is true for an approval of at least that total, so an order that grows needs approval again. An approval ends when its order is replaced: paying the replaced order is checked against the limits again, and it can't be approved any more.

- **Asking.** The Business account step reports the reason on `approval` and doesn't save. With `requestApproval`, `RequestAsync` sets the approval pending, gives the order an `OrderInvoice` (so it outlives its checkout, which puts it back to `Draft` when it ends, and is paid from the buyer's orders), and emails the account's admins.
- **Blocking.** `B2BApprovalPaymentGate` (`ICheckoutPaymentGate`) refuses payment for an order that needs approval it doesn't have, whoever pays it and whatever path they took. For an account with a budget it checks under the account's lock (`IDistributedLock`, key `B2BApprovalService.GetBudgetLockKey(accountId)`, `B2B_BUDGET_{accountId}`), and an order that passes gets its `BudgetHold` committed before the lock is let go, so two buyers paying at once can't both spend the rest of the budget. The hold keeps which checkout made it (`BudgetHold.CheckoutSessionId`) and counts until the order is paid or ended by the store, or that checkout fails, is canceled or expires: an order the store sent to pay, or one sent for approval, goes back to unpaid then and stays open. Nothing is written to the order when its checkout ends, since another page may be saving it: `GetSpentThisMonthAsync` asks which checkouts ended (`ILiveCheckoutLookup.ListEndedSessionIdsAsync`) and leaves their holds out. When another checkout of the order begins paying, its hold replaces the earlier one. When the lock is busy the payment is refused with a try-again message. `QuoteService.CanPay` is false for a pending or rejected approval, so no pay link is offered.
- **Deciding.** `DecideAsync(account, order, approve, adminName, note)` records it and emails the buyer, and a buyer of the account who asked for an order that isn't theirs, with the order's pay link when it isn't among their orders; a rejected order is canceled with `OrderCancelReason.Rejected`.

## Punchout (OCI)

`PunchoutController` serves:

| Route | |
| --- | --- |
| `POST punchout/oci/{accountId}` (and `GET` only for an account with **Allow link sign-in**) | Takes the key as `PASSWORD` or `key`, `HOOK_URL` and `~TARGET` from the posted form (from the query string in link mode). A `GET` for an account without link mode answers `405`, so the key never lands in access logs and another site can't sign a visitor in with a link. Refuses (401) an unknown account, one that doesn't buy as a business, a wrong key (compared by hash in fixed time), a `HOOK_URL` that isn't absolute `https` (or `http` on loopback) or carries user info, a punchout user who isn't one of its members, is disabled or locked out, can't sign in (`SignInManager.CanSignInAsync`), or has **Access admin panel**, and one the site's login policies refuse (every `ILoginFormEvent.ValidatingLoginAsync`, as for the buyer's own sign-in). A refusal is logged without the account's id. Otherwise signs the punchout buyer in with a `punchout` claim (the account id), keeps `{ AccountId, HookUrl, Target, UserId }` in a data-protected `punchout` cookie, raises `LoggedInAsync`, and opens the home page. The cookie counts only while the browser is signed in as that buyer: after signing out, or in as somebody else, there is no punchout and nothing is transferred. |
| `GET punchout/oci/transfer` (`PunchoutTransfer`) | Renders the `PunchoutTransfer` shape: a form of OCI fields that posts itself to the `HOOK_URL` in the target frame (`_top`, `_parent`, `_self` or `_blank`). |

**Upgrading:** a procurement system that starts the punchout with a link (OCI link mode, a `GET` with the key in the address) now gets `405` until **Allow link sign-in** is ticked on the account. One that posts the form needs no change. An account whose punchout settings were never saved is refused the same way. A punchout that was open during the upgrade starts again from the procurement system, since its cookie doesn't name the buyer.

`PunchoutCartActionProvider` adds **Transfer to your procurement system** to the cart while the cookie is there. `PunchoutService.ToOciFields(pricing)` writes, for each line that can be bought, numbered from 1: `NEW_ITEM-DESCRIPTION[n]` (40 characters, the full title in `NEW_ITEM-LONGTEXT_n:132[]` when longer), `QUANTITY`, `UNIT` (`EA`), `PRICE` (one unit with its add-ons, invariant), `PRICEUNIT` (`1`), `CURRENCY`, `VENDORMAT` (SKU) and `EXT_PRODUCT_ID` (content item id). The cart stays; the order is placed in the procurement system.

The store's sign-in cookie is `SameSite=Lax`, so open the punchout in a top-level window, not a frame of the procurement system. A site with a content security policy has to allow the hook's origin in `form-action`.

## API

| Endpoint | |
| --- | --- |
| `GET account/business` | The buyer's account: role, order limit, terms, what it owes, locations. |
| `GET account/business/approvals` | For an admin: orders waiting for approval (`ApiB2BAccountApproval`). |
| `POST account/business/approvals/{orderId}` | For an admin: `{ approve, note }`; 204, or 409 when it isn't waiting. |
| `PUT checkout/{id}/business` | `{ purchaseOrderNumber, requestApproval }`; an order that needs approval answers 400 with the reason, or "sent for approval", on `approval`. |
| `POST`/`DELETE checkout/{id}/account` | Puts the rest on the account's terms, or takes it off. |

`ApiOrder` carries `accountId`, `purchaseOrderNumber`, `quote` and `approval`.

## Admin and permissions

<YouTube video="accounts-b2b-administration" title="Video of the administrator side of Accounts and B2B: the features, permissions, price lists, the approval trail, reports and deployment" />

| Screen | Permission | Default roles |
| --- | --- | --- |
| The **Business buying**, **Buyers** (order limits), **Payment terms** and **Punchout (OCI)** cards on the account editor, and the business buying cards on the account's page | `ManageB2BAccounts` (**Manage B2B accounts**) | Administrator |
| The **Account membership** card of the user editor, which makes a user a buyer of an account, and the account's **Members** tab | `ManageAccountMembers` (Account Members) | Administrator |
| **Commerce** → **B2B accounts**: Orchard Core's content list of the account types with the B2B part, with `b2b:true`. `b2b:false` lists the items that don't buy as a business, accounts saved before the part was added included. | `ListContent` and `ManageB2BAccounts` | Administrator |
| **Commerce** → **Price lists** (`PriceListsAdminController`, admin route `b2b/price-lists`), on Orchard Core's `AdminList` | `ManageB2BAccounts` | Administrator |
| The storefront **Business account** page (`account/business`) | An account buyer; approvals for its admins | |

The content list's `b2b:` term narrows any content list to the accounts that buy as a business (`b2b:true`) or that have the part turned off (`b2b:false`).

## Recipes and deployment

<YouTube video="accounts-b2b-administration" title="Video of the Accounts and Price Lists deployment steps and the Account column of the export" start={346} end={398} />

Accounts are content items, so the `ContentDefinition` and `Content` steps carry them with their `B2BAccountPart`. Price lists have a step of their own:

```json
{
  "name": "PriceLists",
  "PriceLists": [
    {
      "ItemId": "4b7g3ke0q7mnvf3fbzbbyemqtn",
      "Name": "Wholesale",
      "PercentOff": 10,
      "Currency": "USD",
      "Entries": [ { "Sku": "HAT-22069", "UnitPrice": 24.5 } ]
    }
  ]
}
```

A list is matched by `ItemId`, then by name, so running the step again updates rather than duplicates. The **Price lists** deployment step (`PriceListsDeploymentStep`, under Commerce) exports every list in this shape. With CrestApps Recipes on, both are described by a schema (`PriceListsRecipeStepSchema`, `PriceListsDeploymentStepSchema`).

## Report Builder data source

<YouTube video="accounts-b2b-administration" title="Video of the B2B accounts data source in the Report Builder" start={286} end={346} />

The **B2B accounts** data source (technical name `B2BAccounts`) lets the [Report Builder](report-builder/index.md) and Orchard Core data pipelines read the accounts that buy as a business, their buyers, and the price lists they buy on. It is registered when the Accounts B2B feature and **Data Pipelines Core** (`OrchardCore.DataPipelines.Core`) are both enabled. The Report Builder enables Data Pipelines Core. Every data set needs **Manage B2B accounts** (`ManageB2BAccounts`). A person without it does not see the data sets, and a report that reads them gets no rows.

| Data set | Display name | Rows |
| --- | --- | --- |
| `B2BAccounts` | B2B accounts | One per published account with the B2B part. The `AccountId` of the Orders data set refers to it. |
| `B2BBuyers` | B2B buyers | One per person who buys for an account. |
| `PriceLists` | Price lists | One per price list. |
| `PriceListEntries` | Price list entries | One per price a price list sets for a SKU. |

Accounts are read from their published version through `B2BAccountIndex`, and price lists newest first by their index rows; the data sets have no main date. A join on **Account ID** is applied in the database; other filters, and grouping, are applied after the read. The credit limit, the monthly budget and a buyer's order limit are in the store's currency, and the **Currency** field next to them names it. The punchout key is never exposed.

### B2B accounts

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Account ID | The account's content item id. |
| `Name` | Name | The account's title. |
| `TaxId` | Tax or VAT number | |
| `BillingEmail` | Billing email | |
| `IsEnabled` | On | The part is on and the account is published. |
| `BuyerCount` | Buyers | |
| `AdminCount` | Admins | The buyers with the Admin role. |
| `LocationCount` | Locations | |
| `PriceListId` | Price list ID | Refers to `PriceLists`. Empty when the account pays the store's prices. |
| `PunchoutEnabled` | Shops by punchout | |
| `OffersTerms` | Buys on terms | |
| `NetDays` | Net days | |
| `DepositPercent` | Deposit (%) | |
| `RequirePurchaseOrder` | Purchase order required | |
| `Currency` | Currency | The store's currency. |
| `CreditLimit` | Credit limit | In the store's currency. Empty for no limit. |
| `MonthlyBudget` | Monthly budget | In the store's currency. Empty for no budget. |
| `CreatedUtc` | Added | When the account was created. |
| `ModifiedUtc` | Last changed | When the account was last saved. |

### B2B buyers

Each account gives its buyers, its members, in their order, members without a user included. The buyers are read with their account, so a join on **Account ID** is applied in the database. A join on **User ID** is applied after the read.

| Field | Display name | Notes |
| --- | --- | --- |
| `AccountId` | Account ID | Refers to `B2BAccounts`. |
| `AccountName` | Business account | |
| `B2BAccountEnabled` | Orders on account | |
| `Position` | Buyer number | The buyer's place in the account, from 1. |
| `UserId` | User ID | Refers to the Users data source. |
| `UserName` | User name | |
| `Email` | Email | |
| `Role` | Role | `Buyer` or `Admin`. |
| `Currency` | Currency | The store's currency. |
| `OrderLimit` | Order limit | The most an order the buyer places may come to before an account admin approves it, in the store's currency. Empty for no limit. |

### Price lists and price list entries

All prices by SKU are in the price list's currency, which the **Currency** field names. A join on the price list and a filter on its name are applied in the database.

| Field | Display name | Data set | Notes |
| --- | --- | --- | --- |
| `ItemId` | Price list ID | Price lists | Identifies the price list. |
| `PriceListId` | Price list ID | Price list entries | Refers to `PriceLists`. |
| `Name` | Name | Price lists | |
| `PriceListName` | Price list | Price list entries | |
| `PercentOff` | Percent off | Price lists | The percentage off every product the list does not price by SKU. Empty when there is none. |
| `Currency` | Currency | Both | The currency of the list's prices by SKU. |
| `EntryCount` | Prices by SKU | Price lists | |
| `CreatedUtc` | Added | Price lists | |
| `ModifiedUtc` | Last changed | Price lists | |
| `Position` | Price number | Price list entries | The price's place in the list, from 1. |
| `Sku` | SKU | Price list entries | |
| `UnitPrice` | Unit price | Price list entries | In the price list's currency. |

## Related modules

- [Accounts](accounts.md): the account type, its picker, search and page.
- [Carts and Orders](carts-and-orders.md): quotes, draft orders and the order's purchase order number.
- [Checkout](checkout.md): steps, tenders and payment gates.
- [Products](products.md#resolving-a-price): `IPriceResolver`.
- [Transactions](transactions.md): what the account owes on its terms.
