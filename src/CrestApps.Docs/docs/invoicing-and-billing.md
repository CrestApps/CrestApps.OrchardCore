---
sidebar_label: Overview
title: Invoicing & Billing
description: "The invoicing and billing modules (invoices, transactions, receipts, documents, subscriptions, installments) and how a debt flows to a payment."
user_manual:
  - user-manual/invoicing-and-billing
---

The invoicing and billing modules bill customers and collect what they owe. They run on their own, without the store: Invoicing depends on Transactions, Payment Terms, Taxation, Business Documents and **Commerce Foundation**, not on the **Commerce** store layer, so a site that only bills has the Commerce menu and the customer account without the store's setup guide. See [The Commerce Foundation and Commerce features](modules/commerce.md#the-commerce-foundation-and-commerce-features).

<YouTube video="invoicing-invoices" title="Video overview of invoicing: finding, creating and issuing invoices, splitting them into payments and what issuing does" />

For the admin screens, see the User Manual's [Invoicing & Billing](user-manual/invoicing-and-billing.md) section.

## Modules

| Module | What it owns | Page |
| --- | --- | --- |
| **Invoicing** (`CrestApps.OrchardCore.Invoicing`, with Estimates, Billing, Collections, Recurring and API features) | Invoices, credit and debit notes, estimates, deposits and payment schedules, approvals and revisions, billing charges, time and usage, late fees, statements, recurring plans, the invoices of orders and of deferred debts, the API, AI tools, workflows, webhooks and reports | [Invoicing](modules/invoicing.md) |
| **Proposals** (`CrestApps.OrchardCore.Proposals`) | Estimates a client signs online, which become an agreement and its first invoice, and renewals by a proposal | [Proposals](modules/proposals.md) |
| **Agreement Billing** (`CrestApps.OrchardCore.Agreements.Invoicing`) | The invoices of agreements: recurring lines, hours past the plan, milestones and top-ups, collected by hand or charged automatically | [Agreement Billing](modules/agreements-invoicing.md) |
| **Transactions** (with Payment Terms, Transaction Reminders and Send Payment Receipts) | The ledger of every amount owed and paid, payment terms, staged reminders, saved-card charging with retries, customer credit and the customer's statement | [Transactions](modules/transactions.md) |
| **Receipts** | Receipt documents and their templates | [Receipts](modules/receipts.md) |
| **Business Documents** (with PDF) | Document templates, number series and the PDF renderer every financial document uses | [Business Documents](modules/business-documents.md) |
| **Bank Debits** (Banking, with Pay by Bank Account for Checkout) | Paying an invoice from a bank account through your own bank's ACH files, with returns | [Bank Debits](modules/bank-debits.md) |
| **Exchange Rates** | Daily rates and the reporting currency invoices record their issue day's rate in | [Exchange Rates](modules/exchange-rates.md) |
| **Subscriptions** | Recurring plans, the subscription checkout and subscribers | [Subscriptions](modules/subscriptions.md) |
| **Installment plans** | Payment plans charged to a saved card or invoiced on each due date | [Installment plans](modules/installment-plans.md) |

[From a proposal to the payment](contract-to-cash.md) shows how these modules work together for a services business, with example workflows.

Taxes come from [Taxation](modules/taxation.md) (one rounding setting for checkout and invoices), and [Pay Later](modules/pay-later.md) lets a checkout leave a debt that Invoicing invoices, due under the payer's payment term.

## How a debt flows

1. **A debt is written on the ledger.** Issuing an invoice posts a transaction for it. An order paid on account or with Pay Later, a subscription's Pay Later checkout and each renewal write their own debt, and Invoicing issues an invoice that takes it over rather than adding a second one ([Deferred debts](modules/invoicing.md#deferred-debts-renewals-and-other-checkouts)).
2. **The due date follows payment terms.** The invoice's term, the payer's billing-profile term or the default term; Pay Later uses the payer's term, then its own.
3. **The customer is told and reminded.** The invoice is e-mailed with its PDF; Transaction Reminders chase the debt on its schedule, naming the invoice's number.
4. **Payment settles it.** A checkout, a saved-card charge or a payment recorded by staff settles the transaction, and the invoice follows it; credit notes, write-offs and late fees adjust it.
