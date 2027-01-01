---
sidebar_label: B2B Accounts
title: B2B Accounts
description: "Sell to businesses with shared accounts, buyers, payment terms, purchase orders, price lists, budgets, approvals and punchout."
technical_manual:
  - modules/accounts-b2b
---

A business you sell to is an [account](../accounts.md), the same account your sales team keeps its contacts and deals in. Turn on **Business buying** for an account and several people can buy for it. It can pay on account instead of at checkout, have its own prices, and its admins can approve the bigger orders its buyers place. A buyer signs in as themselves and buys for the account.

| | |
| --- | --- |
| **Menu** | **Commerce** → **B2B accounts**, **Commerce** → **Price lists** |
| **Permission** | Manage B2B accounts (choosing who buys for an account needs Manage the users who sign in for accounts) |
| **Feature** | Accounts B2B (it needs Accounts and Orders) |

<AskYourAdmin />

<YouTube video="b2b-accounts" title="Video overview of business accounts: turning on business buying, payment terms, the buyer's checkout and what the account owes" />

## Let an account buy as a business

<YouTube video="b2b-accounts" title="Video of turning on business buying for an account" start={90} end={150} />

1. Open the account, or create one, and click **Edit**.
2. Under **Business buying**, switch on **This account buys as a business**. If you like, enter its **Tax or VAT number** (printed on its invoices) and a **Billing email** that gets its invoices too.
3. Fill in **Payment terms** and the other sections below, and click **Publish**.
4. Add the people who buy for it: on each person's user page, pick the account on the **Account membership** card and choose **Member** or **Admin** (they need a user account first). An admin sees all of the account's orders and approves orders. See [the people who sign in for an account](../accounts.md#the-people-who-sign-in-for-an-account).
5. Once the members are saved, give a buyer an **Order limit** under **Buyers** if their bigger orders need approval.

**Commerce** → **B2B accounts** lists the accounts that buy as a business. Its search box holds the term `b2b:true`; change it to `b2b:false` to list the accounts that do not, or add a name after it to find one account. A user is a member of one account, and buys for it. Switch **This account buys as a business** off to let its buyers buy for themselves again; its orders keep the account.

When a buyer's email is the email of one of the account's contacts, the buyer is linked to that contact, and the account's page shows a **Contact** link next to them.

## The account's page

<YouTube video="b2b-accounts" title="Video of the buyer's Business account page" start={269} end={302} />

Open the account with **View**. With business buying on, its page has a **Business buying** section with its payment terms, what it owes and its buyers, an **Invoices** section with its invoices (with [Invoicing](invoicing.md) on), and an **Orders** section with its orders. See [the account's page](../accounts.md#the-accounts-page).

## Payment terms

<YouTube video="b2b-accounts" title="Video of the payment terms and locations of a business account" start={150} end={198} />

| Field | What it does |
| --- | --- |
| **Net days** | Such as 30: what the account doesn't pay at checkout is invoiced, due in this many days. Leave it blank and the account pays at checkout like anyone else. |
| **Deposit (%)** | The part paid at checkout, such as 20. The rest goes on the invoice. |
| **Credit limit** | The most the account may owe at once. An order goes on account only as far as the limit allows; the rest is paid at checkout. |
| **Buyers give a purchase order number** | A buyer can't place an order without one. It's printed on the invoice. |

At checkout, a buyer gets a **Business account** step after shipping, where they enter the purchase order number. The payment step then has a **Pay on account** box: *Pay a 20% deposit now, and $316 on Northwind Traders's terms, due in 30 days.* Click **Pay on account**, and the order shows what is on account and what is **Due now**; pay that as usual.

<YouTube video="b2b-accounts" title="Video of a buyer's checkout with the Business account step and Pay on Account" start={198} end={269} />

When the account pays its invoice, open it under **Commerce** → **Transactions** and enter the amount under **Record an offline payment**.

<YouTube video="b2b-accounts" title="Video of what the account owes and recording its offline payment" start={302} end={384} />

The invoice is the transaction *on account*, with its purchase order number, due in net days; the deposit is its own transaction. What the account owes shows on the account's page, on the **Business account** page in the buyer's own account, and in [Transactions](transactions.md).

## Locations

The account's **Locations** are the places it has orders shipped to. At checkout, its buyers see them under **Ship to**, marked with the account's name, next to their own saved addresses; a buyer who has no address of their own starts with the account's first location. See [an account's locations](../accounts.md#an-accounts-locations).

## Price lists

<YouTube video="b2b-price-lists-approvals-quotes" title="Video of adding a price list with its prices and attaching it to an account" start={87} end={156} />

A **price list** gives the accounts on it their own prices.

1. On **Commerce** → **Price lists**, click **Add price list**.
2. Name it, such as *Wholesale*. Only staff see the name.
3. Enter a **Percentage off everything else** if you like, such as 10.
4. Under **Prices by SKU**, enter a SKU and its price for each unit on each line, apart by a comma, such as *HAT-22069, 24.50*. Paste them from a spreadsheet if you have many. A variant's own SKU prices that variant.
5. Click **Save**, then choose the list under **Price list** on each account that buys at it.

A product on the list by SKU costs its price there; any other product costs your price less the percentage. Prices are in your store's currency: a buyer shopping in a [market](markets.md) with another currency pays them converted at its rate. A buyer always pays the lower of the list's price and yours, and volume or role discounts don't come off a list price too. Deleting a price list puts its accounts back on your prices.

## Order limits, budgets and approvals

This video follows one business order from the buyer asking for approval to the account paying its balance:

<YouTube video="company-approvals" title="Video of one business order: asking for approval, approving it, paying on account" />

<YouTube video="b2b-price-lists-approvals-quotes" title="Video of order limits, a buyer asking for approval and an admin approving the order" start={156} end={286} />

Two settings send a buyer's order to the account's admins before it can be paid:

- a buyer's **Order limit**: an order over it;
- the account's **Monthly budget**: an order that takes what the account has spent or committed this month past it.

An admin's own orders never need approval, and neither does an order an admin pays.

The order's own account and the buyer who placed it decide, whoever pays it. Someone who opens the order's pay link without signing in, or who doesn't buy for the account, sees the **Business account** step too. They can ask for approval there, aren't told the account's limits or what it spent, and don't have to give a purchase order number. Once an admin approves, the pay link opens the checkout again; a buyer without an account gets it in the email.

A buyer who is signed in and continues a checkout that a shopping assistant started buys for the account too: the checkout has the **Business account** step, and the order counts against the budget.

Limits and budgets are in your store's currency. An order in another currency is converted at your [market's](markets.md) rate. When there is no rate for it, a buyer's order needs approval, and the step says so. The same goes for every buyer's order for an account with a monthly budget while part of what it spent this month is in a currency without a rate: the admin's **Business account** page shows that amount apart. Add a market in that currency, and its orders are converted again.

What counts against the budget is the account's orders this month that are paid, waiting for approval, approved but not paid yet, or being paid (from the moment the buyer begins paying until the order is paid, or its checkout ends without a payment). A checkout that was opened and left doesn't count. When a buyer checks the same cart out again, the first order still counts while its payment may go through, so the new order can need approval until that payment is finished or its checkout expires; a declined payment doesn't count. An order you cancel after it was paid counts for what the store kept: what you refunded or wrote off, or lost in a dispute, doesn't count. Two buyers paying at the same moment take turns, so they can't both spend what's left of the budget: the second one's order is checked with the first one's counted.

When an order needs approval, the buyer's **Business account** step says why and has an **Ask for approval** box to tick. Once they ask, the account's admins are emailed, and the order waits under the buyer's orders as *Waiting for approval*; it can't be paid yet.

An admin approves or rejects it from the **Business account** page of their own account, where waiting orders are listed with who asked, why, and the items. They can add a note for the buyer. The buyer is emailed either way:

- **Approved**: the order shows *... approved this order. Pay it to place it.*, with the admin's note, and **Pay now**. **Pay now** opens the checkout at the **Business account** step again, where the buyer enters the purchase order number once more.
- **Rejected**: the order is canceled.

An order that grows past the total that was approved, such as with more items, needs approval again. One of the account's buyers asks for it, signed in: someone else who opens the pay link can't. The admin's **Business account** page also shows the monthly budget and what's been spent or committed.

## Quotes

<YouTube video="b2b-price-lists-approvals-quotes" title="Video of quotes for an account" start={286} end={318} />

Buyers can ask for a quote from their cart, with their purchase order number, when your store takes quote requests. See [Quotes](carts-and-orders.md#quotes).

## Punchout

<YouTube video="b2b-price-lists-approvals-quotes" title="Video of setting up punchout for an account" start={318} end={382} />

**Punchout** lets an account's procurement system, such as SAP, open your store: the buyer fills a cart, and it goes back to their system, where it's approved and ordered. Your store speaks OCI.

1. Add a user who only buys for the account (not a site administrator), and on their user page pick the account on the **Account membership** card as a **Member**, and save.
2. Under **Punchout (OCI)**, tick **Its procurement system shops here by punchout**, and choose that member as the **Punchout buyer**.
3. Click **Publish**. A message shows the account's new **punchout key** and its **punchout address**. Copy the key now: it isn't shown again.
4. Give the address and key to the business to set up in their procurement system. It sends the key as *PASSWORD* and the address to send carts back to as *HOOK_URL*.

The buyer then opens your store from their system, signed in as the punchout buyer, at the account's prices. On the cart, **Transfer to your procurement system** sends the items, quantities, prices and SKUs back.

To stop a key working, tick **Make a new key** and publish, or turn punchout off.

## Moving price lists to another site

Price lists can be exported with the **Price lists** deployment step and imported with a recipe. Accounts, with their business settings, move with the ordinary content export.

## Related pages

- [Accounts](../accounts.md): the businesses you work with, and their contacts.
- [Carts and orders](carts-and-orders.md): quotes and orders made for a buyer.
- [Checkout](checkout.md): the steps a buyer goes through.
- [Transactions](transactions.md): what an account owes on its terms.
- [Markets](markets.md): prices in other currencies.
