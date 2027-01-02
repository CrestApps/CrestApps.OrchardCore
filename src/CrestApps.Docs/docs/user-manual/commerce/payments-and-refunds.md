---
sidebar_label: Payments and Refunds
title: Payments and Refunds
description: "Review checkout payments, see why one failed, give full or partial refunds and settle refunds paid back by hand."
technical_manual:
  - modules/payments
  - modules/checkout
  - modules/transactions
---

The **Payments** list is a record of every payment the site has tried to take at checkout, whether it went through or not. From it you can **refund** a payment, in full or in part. The **Refunds** list shows every refund and lets you close the ones that had to be paid back outside the site.

Refunding is kept apart from managing transactions on purpose: giving money back can't be undone, so it has its own permission.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Payments**, **Commerce** → **Refunds** |
| **Permission** | Manage payments and refunds |
| **Feature** | Transactions, together with Checkout. The two menu items appear only when Checkout is on. |

<AskYourAdmin />

<YouTube video="commerce" title="Narrated video of the Payments list, a partial refund, and the Refunds list" start={500} end={534} />

## Review payments

1. Open **Commerce** → **Payments**. The newest payments are at the top.
2. To narrow the list, pick a state in the **Any state** list in the list header, or a payment method in the **Any method** list. The list updates as soon as you pick.

The header shows how many payments are on this page and how many match in total. Use the pager under the list to move between pages, and **Items per page** to show more or fewer rows.

### Payment states

| State | What it means |
| --- | --- |
| **Started** | The payment was recorded, and the payment provider has not been asked yet. |
| **Processing** | The provider was asked, and the result is not known yet. A payment from a bank account can stay here for a few days. |
| **Succeeded** | The provider confirmed the payment. Shown in green. |
| **Failed** | The provider declined or could not take the payment. Shown in red. |
| **Canceled** | The payment was canceled before it went through. |
| **Returned** | The payment went through, and the customer's bank took it back later. What it paid is owed again. Shown in red. |

### What each row shows

The row's title is the amount, tax included. For a payment that went through, it is the amount the provider confirmed; otherwise it is the amount the site asked for. When the payment paid a [transaction](transactions.md), the amount links to it.

| Badge | What it shows |
| --- | --- |
| State | The payment's state. |
| **Method** | The payment method used, for example *Credit or debit card (Stripe)* or *Pay Later*. |
| **Updated** | When the payment last changed. |
| **Tax included** | The tax in the amount, when there was any. |
| **Gateway reference** | The payment provider's own reference for the payment. Use it to find the same payment in the provider's dashboard. |

When a payment **Failed**, the reason the provider gave is shown in red under the row, for example a declined card. Hover over a badge to see its name.

The buttons on the right:

- **Transaction** opens the transaction the payment paid, when it paid one.
- **Refund** opens the refund form. It appears only on a payment that **Succeeded** with money actually taken, so not on a Pay Later promise: settle a Pay Later balance on its [transaction](transactions.md) instead.

## Handle payment issues

**Commerce** → **Payment issues** lists what went wrong with money and needs a person, open ones first. Do what the row says, then click **Mark resolved**. These issues are about payments that are decided late, and about the currency of older orders:

| Issue | What to do |
| --- | --- |
| **A payment was returned or taken back** | The payment had gone through, and the customer's bank took it back. The balance is owed again and reminders start again. Ask the customer how they want to pay. Nothing is charged again until you do it. When part of the payment had been refunded, the issue says so: the customer got that part twice. With Accounting sync on, it also tells that a payment was voided or removed in the accounting package; reverse it on the invoice if the money was not kept. |
| **The outcome of a payment is unknown** | The provider never said whether it took the money. Look for the payment in the provider's dashboard. If the money was taken, the site records it once the provider reports it. The issue can also be about a payment the customer opened and left, which the provider can't close; cancel it in the dashboard, and the charge goes on. If no money was taken and the provider can't say so, click **Not taken** on the transaction (see [A payment being processed](transactions.md#a-payment-being-processed)). |
| **A saved payment method could not be charged** | The customer was asked to pay. When the issue says the payment method can't be charged any more, ask the customer for another one. When it says that the payment method is still being checked, or that a bank debit isn't collected because of such a check, the customer was not asked to pay: finish the check of their bank account, or cancel the charge or the debit and ask them to pay another way. |
| **A payment was not applied in full** | A payment cleared after the balance was paid another way, or was taken for an order that is canceled, already paid or never became paid. Refund it, or give the customer credit. When the issue says to refund it from the order's page, do it there: the page knows what was given back since. The amount is what is left of the payment after the refunds you made here. The issue also says when a refund of it is still open, when one was made at the payment provider, or when store credit was given for the order: look at those first, so the customer isn't given the money twice. When the payment method was turned off since, it says to check first whether the money was taken at all. With Accounting sync on, it also tells that a payment entered in the accounting package could not be recorded here. |
| **A paid order was not fully delivered** | The customer paid for something they didn't get, such as a site you [gave up](sites.md#give-up-a-site). Give it to them by hand, or refund what they paid and didn't get back, and cancel the subscription it was sold with. The issue of a site names no amount: look it up under **Payments** and **Transactions**. |
| **Nobody was told about a payment** | A reminder, an invoice or a receipt was for an account that has no billing contact. Give the account a member who manages its billing, or a billing e-mail address, and tell them about this payment yourself. Later notices go to them. It is recorded once per transaction. |
| **A refund failed** | A checkout could not be completed, and giving the money back failed, or a sale on a card reader was voided when its card had been charged already. Refund the payment in the provider's dashboard. |
| **A paid order was not fully delivered** | An order paid later was paid, and something it held back until then, such as a download or a membership, was not handed over. Give what is missing to the buyer by hand. |
| **An order has no currency** | An order from before an update was saved without its currency, and something on it is priced in another currency than your store's. Your site can't tell which one its prices are in, so its buyer can't pay it. Open the order, choose **Edit**, check its prices and save it. The issue closes by itself. When an invoice or estimate was made for the order in another currency than its products are priced in, void the invoice or cancel the estimate first. While it's still a draft, delete it instead; an invoice that waits for approval becomes a draft again when it's rejected. When the issue says to ask the buyer to order again, the order came from their own checkout and can't be edited: cancel it. While the buyer has a checkout open, **Edit** isn't shown: wait until it has ended, normally a day after they last used it, or cancel the order, which closes the checkout and this issue, and make a new one. It can't be canceled while a payment is being processed. When the issue says that the order is paid, there is nothing to edit: look up how it was paid, then click **Mark resolved**. |
| **An order was charged in another currency than its prices** | An order from before an update was charged the number of its prices in your store's currency, such as USD 20.00 for a product that costs €20. Compare the two amounts, then refund the buyer or ask for the difference. |

## Refund a payment

<YouTube video="payments" title="Video of the payments list and a refund" start={266} end={308} />

1. Open **Commerce** → **Payments** and find the payment. Picking **Succeeded** in the **Any state** list helps.
2. Click **Refund**. The **Refund payment** page shows the **Method**, the provider's **Payment** reference, how much was **Collected**, and how much is **Already refunded**.
3. Check **Amount to refund**. It starts at everything that can still be refunded. Lower it for a partial refund.
4. Type a **Reason**. It is kept with the refund, so anyone reading the list later knows why the money went back.
5. Click **Refund**, then click **Refund** again in the **Refund the customer** confirmation box. Click **Cancel** to back out.

| Field | What it does |
| --- | --- |
| **Amount to refund** | How much to give back, in the payment's currency. It must be more than zero and no more than what is left to refund. Tax is refunded in the same proportion, using the tax that applied when the payment was taken. |
| **Reason** | Why the money is going back. Shown under the refund in the **Refunds** list. |

You can refund one payment several times, for example half now and the rest later, until the whole amount is refunded. A refund that is still being processed already counts toward **Already refunded**, so the same money can't be refunded twice.

After you confirm, the site tells you what happened:

| Message | What it means |
| --- | --- |
| *The refund was completed.* | The provider sent the money back. |
| *The refund failed:* followed by a reason | The provider refused the refund. Nothing was sent back. |
| *This payment method cannot refund automatically. The refund was recorded for you to settle by hand.* | Pay the customer back yourself, then [mark the refund settled](#settle-a-refund-by-hand). |
| *The refund was submitted and is still being processed.* | The provider hasn't confirmed it yet. Check the **Refunds** list later. |
| *A refund for this payment is waiting to be settled by hand.* | An earlier refund of the same payment **Needs manual settlement**. [Mark it settled](#settle-a-refund-by-hand) first, then refund again. |
| *The refund couldn't be started.* | Another refund of the same payment is still in progress, or the payment changed after the page opened. Nothing was sent. Reload the page and try again. |

## What the customer is told

When a refund of a payment on a transaction succeeds, and the **Send Payment Receipts** feature is on, the customer is sent a notice titled *Your refund of*, followed by the amount. It says the money went back to the card or account they paid with and can take a few business days to appear on their statement. Customers with an account get it through the site's notifications; guests get it by email. The transaction's **Timeline** notes that the customer was told. See [Invoices and Receipts](invoices-and-receipts.md#refund-notices).

A finished refund is also recorded on the transaction it gives money back for: its **Timeline** gets a **Refunded** entry with the amount and reason, its summary shows the total **Refunded**, and once everything paid has been refunded its status becomes **Refunded**. After a partial refund the transaction stays **Paid**. A refund never makes a transaction collectable again.

## Review refunds

1. Open **Commerce** → **Refunds**. The newest refunds are at the top.
2. To narrow the list, pick a status in the **Any status** list in the list header, or a payment method in the **Any method** list.

The row's title is the amount refunded. Its badge shows the status:

| Badge | What it means |
| --- | --- |
| **Refunded** | The money went back to the customer. |
| **Needs manual settlement** | The site couldn't send the money back itself. |
| **Requested** | The refund was recorded, and the provider has not been asked yet. |
| **Processing** | The provider was asked, and has not confirmed it yet. |
| **Failed** | The provider refused the refund. |
| **Canceled** | The refund was canceled before it was sent. |

The row also shows the **Method**, when it was **Updated**, and the **Tax refunded**. Under the row is the reason you typed, in grey, or the reason it failed, in red.

## Settle a refund by hand

A refund **Needs manual settlement** when the site can't send the money back itself, for example for a payment method with no online refunds, or when the payment collected tax and the site can't work out how much of it to give back. Pay the customer back yourself, by bank transfer, check or through your payment provider's dashboard, then record it:

1. Open **Commerce** → **Refunds**. Picking **Needs manual settlement** in the **Any status** list helps.
2. Optionally, type your own reference for the repayment, such as a bank transfer number, in **Reference** on the refund's row.
3. Click **Mark settled**, then click **Mark settled** in the confirmation box.

The refund becomes **Refunded**, and the customer is told as described above. Only a refund that **Needs manual settlement** can be marked settled, and it can't be undone.

## Related pages

- [Transactions](transactions.md): balances customers still owe, and recording payments taken outside the site.
- [Payment providers](payment-providers.md): the payment methods customers can use.
- [Checkout](checkout.md): how customers pay.
