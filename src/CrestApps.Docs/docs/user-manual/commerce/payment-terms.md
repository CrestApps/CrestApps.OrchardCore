---
sidebar_label: Payment Terms
title: Payment Terms
description: How to keep the store's payment terms, such as Net 30 or Due on receipt, with an optional discount for paying early.
technical_manual:
  - modules/transactions
---

A **payment term** says when a bill is due after the day it is issued, such as *Net 30* (30 days later) or *Due on receipt*, and can offer a discount for paying early, such as 2% when paid within 10 days. You keep the list of terms once, and the features that set due dates pick from it.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Payment Terms** |
| **Permission** | Manage payment terms |
| **Feature** | Payment Terms |

<AskYourAdmin />

<YouTube video="payment-terms" title="Video of the payment terms, how to add one and where it is chosen" />

## The list of terms

Open **Commerce** → **Payment Terms**. Each row shows the name, when the bill is due (for example *30 days after issue*, *End of the month* or *Day 15 of the next month*), the early-payment discount if there is one, and **Turned off** for a term that can no longer be chosen. Type part of a name in **Search** and press Enter to find a term. The list follows the layout chosen for admin lists, as a list or as a grid.

## Add a term

<YouTube video="payment-terms" title="Video of adding a payment term, its four ways to be due and an early-payment discount" start={77} end={216} />

1. Click **Add Payment Term**.
2. In **Term**, enter the **Name** printed on documents, such as *Net 30*. **Notes** are for staff only.
3. In **When It Is Due**, pick one of these in **Due**:
   - **Due on receipt**: due on the day the document is issued.
   - **A number of days after the issue date**: enter the **Days**, such as 30.
   - **End of the month, plus a number of days**: due on the last day of the month the document is issued in, plus the **Days** (0 for the last day itself).
   - **A day of the next month**: enter the **Day of the next month**, from 1 to 31. When the month has fewer days, the bill is due on its last day.
4. To record a discount for paying early, enter the **Discount (%)** under **Early-Payment Discount** and for how many days it is **Offered for (days)**, counted from the issue date with the last day included. Leave the discount empty for none. The site stores and lists the discount; it does not take it off an invoice or a payment for you.
5. Click **Save**.

Dates are counted in your site's time zone, so a term never moves a bill to a different day.

## Change or stop using a term

<YouTube video="payment-terms" title="Video of changing a payment term or turning it off" start={216} end={251} />

Click the term's name, or **Edit**, change it and click **Save**. Documents already issued keep the due date they were given.

To stop using a term without deleting it, clear **Can be chosen for new documents**. To delete it, click **Delete** and confirm. Documents already issued keep the term's name and due date.

## Where a term is chosen

<YouTube video="payment-terms" title="Video of where a payment term is chosen" start={251} end={322} />

A term is picked from this list in these places:

- **Settings** → **Commerce** → **Invoicing**: **Default payment term**, for new invoices.
- The **Payment** card of an invoice.
- The **Invoice** card of a recurring plan.
- The **Pay Later** card of **Settings** → **Commerce** → **Offline Payments**.

## Move terms to another site

<YouTube video="payment-terms" title="Video of copying the payment terms to another site" start={322} end={352} />

Payment terms can be exported in a deployment plan (step **Payment terms**) and imported with a recipe.

## Related pages

- [Transactions](transactions.md)
- [Invoices and Receipts](invoices-and-receipts.md)
