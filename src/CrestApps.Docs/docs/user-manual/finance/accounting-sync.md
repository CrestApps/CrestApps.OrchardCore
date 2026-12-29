---
sidebar_label: Accounting sync
title: Sync Invoices and Payments with Your Accounting Package
description: "Send issued invoices and credit notes to QuickBooks Online or Xero once, bring the payments recorded there back to their invoices, map customers and items, follow the sync log, and release prepaid revenue each period."
technical_manual:
  - modules/accounting-sync
---

The accounting sync sends each invoice and credit note to your accounting package when it is issued, and records on the invoice the payments you enter in the package. The site keeps billing; the package keeps the books.

| | |
| --- | --- |
| **Menu** | **Settings** → **Integrations** → **Accounting**; **Commerce** → **Accounting sync** → **Sync log** and **Mappings** |
| **Permission** | Manage the connections to outside systems for the settings; Manage the accounting mappings and retry the accounting sync; View the accounting sync log; View the amounts of the accounting sync to see amounts |
| **Feature** | Accounting Sync, and the feature of your package: QuickBooks Online or Xero |

<AskYourAdmin />

## Connect your package

1. Create an app in your package's developer portal and keep its client ID and client secret.
2. Under **Tools** → **Data connectors** → **Connections**, add an **HTTP API** connection with OAuth 2 sign-in: the client ID and the client secret. Leave the addresses empty unless you use a sandbox.
3. Under **Security** → **Secrets**, add a text secret with the refresh token of your package's sign-in.
4. Go to **Settings** → **Integrations** → **Accounting**, choose the **Accounting package**, the **Connection**, the **Company**, the **Refresh token secret** and the **Webhook key** (the key your package signs its webhooks with: type it, or choose a secret that holds it), and save.
5. Give your package the webhook address shown on the page, so payments come back.

**Send documents issued from** is set to the day you choose the package: earlier invoices and credit notes are not sent. Move it back to send them: up to 500 documents are queued every few minutes until all of them are.

## What is sent and what comes back

- **Send issued invoices** and **Send issued credit notes**: each goes out once, as it was issued. A credit note goes after the invoice it credits.
- **Bring back payments**: a payment you record in the package on an invoice the site sent is recorded on that invoice, once. Only money counts: when QuickBooks Online applies a credit memo to an invoice, the credit is not recorded as a payment (the site has it already as the credit note it sent).
- **Voided invoices**: when you void an invoice the site sent, or replace it with another invoice, the sync voids it in the package too, so the package doesn't count it twice. Xero won't void an invoice that has payments; the entry then fails with Xero's reason, and you reverse the payment in Xero and click **Retry**.
- Nothing else comes back, and a document is never edited in the package after it is sent. To correct an invoice, issue a credit note.
- **Tax in Xero**: Xero works the tax out from each line's tax rate, so map each tax category you use to a Xero tax rate. A document with a taxed line whose category isn't mapped is not sent: its entry fails and says which line; map the category and click **Retry**. If Xero works out another total than the site's, the entry fails with both totals, for you to correct the document in Xero.

## Payments you have to look at

Some payments in the package can't be put on the invoice for you. With Checkout on, each appears once under **Commerce** → **Payment issues**:

- **The invoice can't take the payment**: it is void or paid already, or the payment is in another currency or more than what is owed. If the invoice shows the same money already, such as an online payment you also entered in the package, click **Mark resolved**. Otherwise refund the customer, or keep the money as their credit.
- **The package voided or deleted a payment** that is on the invoice here. The payment stays on the invoice until you decide. If the money was not kept, reverse the payment on the invoice's transaction, so it is owed again.

Without Checkout, the payment's entry in the **Sync log** says the same.

## Map customers and items

The sync finds or creates the customer and the items of each document the first time. Use **Mappings** to point a customer, a product, a kind of line (such as time) or a tax category to a record the package already has. Choose the site's customer by name, and, once the package is chosen and its connection set up, pick the package's customer, item or tax code from the package instead of typing its id. A product, a kind of line or a tax category is still entered by its id or code. Lines with no product use the **Default item**, which is also picked from the package once it is connected.

## Follow the sync log

**Sync log** lists every document, payment check and release with its state, attempts and last error. A package that is down is tried again later on its own: after a minute, then longer each time, ten times. When an entry fails for good, fix the cause and click **Retry**. An entry that waits for you, such as a line with no item, says what to do. **Sync now** sends what was missed; it is unavailable until an accounting package is chosen.

## Release prepaid revenue

Blocks of hours and retainers are paid before the work. With **Deferred revenue item** set, their invoice lines post to it. With **Release prepaid usage each period** checked and the **Deferred revenue account** and **Revenue account** set, each ended period sends one journal for the work used and the allowance that expired, from deferred revenue to revenue. The package does the revenue accounting.
