---
sidebar_label: Agreement Billing
title: Agreement Billing
user_manual: user-manual/administration/agreement-billing
description: "Bills agreements through Invoicing: recurring lines on recurring plans, the overage of closed periods, milestones and top-ups, each exactly once, collected by hand or charged automatically."
---

**Agreement Billing** (`CrestApps.OrchardCore.Agreements.Invoicing`) bills [agreements](agreements.md) with [Invoicing](invoicing.md). Agreements knows nothing of invoices: this module is the bridge, and it uses only the `.Abstractions` and `.Core` projects of both.

| Project | Holds |
| --- | --- |
| `CrestApps.OrchardCore.Agreements.Invoicing.Abstractions` | `IAgreementBillingService`, `IAgreementBillingObserver`, `AgreementBillingTerms`, `AgreementBillingRecord`, `AgreementBillingSettings`, `AgreementCollectionMode`, `AgreementInvoicingPermissions` |
| `CrestApps.OrchardCore.Agreements.Invoicing` | The **Agreement Billing** feature, which depends on **Agreements**, **Invoicing** and **Invoicing Recurring** |

Charging automatically also needs [Checkout](checkout.md) with a payment provider that charges saved payment methods. Without it, invoices are issued and stay unpaid.

## What is billed

| Charge | Billed | Key |
| --- | --- | --- |
| A period of a recurring line | In advance: the first day it covers. In arrears: the last | `line:{line}\|{frequency}\|{timing}\|{first day of the period}` |
| The overage of a closed period of an hours entitlement | When the period closes, at the rate it closed with | `overage:{closed period id}` |
| A milestone | When it is billable: on its due day, or when it is marked so | `milestone:{milestone}` |
| A top-up with a price | When it is bought, in the same transaction. Refused when the agreement is charged automatically and its account has no payment method; a card declined afterwards leaves its invoice unpaid, and the top-up stays | `topup:{purchase}` |

This module is the only one that bills the overage of an agreement. A feature that bills time must leave out the time an agreement covers, its overage included, or the customer pays twice.

Money entitlements and retainers stay hidden: nothing counts what is billed against them yet.

### Once

Each agreement has an `AgreementBillingRecord` with one `AgreementBillingCharge` per billed thing, under its key. A charge and its draft invoice are saved in one transaction, and the record refuses to be saved from a copy someone else changed since. So whatever repeats (an observer told twice, two servers, the hourly run beside **Bill now**), only one transaction holding a charge can commit, and an invoice without its charge is never stored. A process that stops before the invoice is issued leaves a draft the next run issues.

The recurring plans are only the schedule: one per frequency and timing, under **Commerce** → **Recurring invoices**. The lines of a run come from the agreement, not from the plan, so losing or repeating a plan changes no charge.

### Amounts

Amounts are `decimal`, rounded to the currency's own precision, halves away from zero.

- **Prorated lines** (`ProRata` `Daily`) are billed by the day: the amount through a day is the period's amount times the days so far over the days of the period, rounded, and a part is the difference between two such amounts. The parts of a period always add up to the whole.
- **Other lines** are billed whole, once per period, however few days it covers, and are never credited. A period that runs past the end of a renewed agreement belongs to the renewal.
- **Quantities** from a quantity source are read when the period is first billed and kept. While one can't be read, the line waits and the agreement's page says so.
- **Lines below zero** come off an invoice whose sum is above zero. An invoice of zero or less is never made: the discount waits for the next one.
- **Currency** is the agreement's, and is fixed by its first charge. Changing it afterwards stops the billing with a message.

### From when

Nothing due before the record's `BillFrom` is billed. It is the day set on the agreement; else its start, when it started at most 31 days before its billing starts; else today. A renewal keeps the day of the agreement it renews. An agreement that was there before this feature is found by the hourly run and billed from that day, by hand, whatever the settings say: nobody is charged without someone choosing it.

Turning the feature off loses nothing. Its plans wait, since a plan whose `Source` isn't registered never runs, and the first run after it is back on bills what came due, once.

### Changes

| What happens | What billing does |
| --- | --- |
| Suspended | The plans pause and nothing is billed. The day it is suspended isn't billed, the day it resumes is. Once it resumes or ends, the days off are credited if they were billed |
| Canceled or ended | The plans stop. What was due is still billed, and so is the overage of its last period when it closes |
| Amended | Each day is billed on the terms in effect that day, from the amendment's effective day. More of something inside a billed period is a charge for its days, less is a credit |
| Renewed | The renewal has plans of its own from its first day |
| Canceled with a renewal that hasn't started | Neither is billed any more |
| Expired, then given a later end | It goes on where it stopped: its plans run again, and only the days that weren't billed are |
| Hours removed | Their period closes at the change and its overage is billed at the rate it had |
| Work that turns up after a period closed | It is billed as Agreements counts it: with the next period, or as a record of its own, which is a line of its own. A closed record keeps its days, hours and rate, whatever the agreement's terms or time zone become |
| Collected by hand from now on | Scheduled charges are canceled, and no invoice is charged any more |

**Credits.** Days that were billed and no longer run go on a **draft** credit note of the invoice that billed them. Someone reviews and issues it, and decides whether it lowers what is owed, is refunded or is kept as credit. With `CreditUnusedDays` off, there is no credit note and the days are waived.

## How it is collected

`AgreementBillingTerms`, stored in the agreement's `Properties`, has the `CollectionMode` and `BillFrom`. Without a mode, the agreement takes the settings' default when its billing starts.

| Mode | Plans | Invoices |
| --- | --- | --- |
| `Manual` | `Issue` | Issued, sent when the settings say so, never charged |
| `AutoPay` | `IssueAndCharge` | Issued and charged to the account's default payment method when they are due |

Invoices are billed to the account (`PartyRef` of kind `Account`), so only the account's own [payment methods](checkout.md) are charged, and the default is looked up at the charge.

When an agreement is charged automatically and its account has no default payment method, the record keeps since when (`PaymentSetupMissingSinceUtc`), observers are told once, and the agreement's page shows it with a link to the account's payment methods page. The page clears as soon as there is one. The record, the event and the charge of open invoices follow on the next hourly run or with **Bill now**.

## Pages

- **The agreement's Billing card** (`AgreementBillingDisplayDriver`): how it is collected and from when, and, with **View invoices**, the next invoice, the plans, the last five invoices, what is missing or overdue, and **Bill now** (needs **Manage agreements** and **Issue invoices**).
- **Settings → Agreements → Billing** (`AgreementBillingSettings`; **Manage the agreement billing settings**): the default collection, the payment term, whether invoices collected by hand are e-mailed, and whether unused days are credited.

Customers find their invoices where all their invoices are, and see only those of accounts whose billing they have access to.

## Use it from code

```csharp
// What was agreed when it was accepted, on the agreement before it is activated.
agreement.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
await agreements.CreateAsync(agreement);
await session.SaveChangesAsync();
await lifecycle.ApplyAsync(agreement.ItemId, AgreementAction.Activate);

// Billing starts with the activation; this makes sure of it, and gives what was billed or why nothing was.
var result = await billing.StartAsync(agreement.ItemId);
```

`AgreementBillingStart` gives `StartAsync` a mode and a first day for an agreement without terms of its own. Its activation may have issued an invoice by then, so they count for what follows.

`IAgreementBillingService`:

| Member | What it does |
| --- | --- |
| `StartAsync(agreementId, start)` | Starts the billing of an agreement in force and brings it up to date. Repeating it bills nothing more |
| `SyncAsync(agreementId)` | Brings it up to date: plans, what is due, credits, payment |
| `SyncDueAsync()` | Every agreement that needs it; the **Agreement billing** background task runs it hourly |
| `FindAsync(agreementId)` | The billing record, or `null` |

`IAgreementBillingObserver` hears `OnPaymentSetupMissingAsync`, `OnPaymentSetupCompletedAsync`, `OnOverdueAsync` (with the invoice) and `OnPaymentsCurrentAsync` (nothing is overdue any more), each at least once, so do nothing the second time.

With **Workflows** on, they are the events **Agreement Payment Setup Missing**, **Agreement Payment Setup Completed**, **Agreement Overdue** and **Agreement Payments Current**.

## Recipes and deployment

The settings travel in Orchard Core's `Settings` step, exported by the **Agreement billing settings** deployment step. How an agreement is collected travels with the agreement, in the [`Agreements` step](agreements.md#recipe-and-deployment):

```json
{
  "steps": [
    {
      "name": "Settings",
      "AgreementBillingSettings": {
        "DefaultCollectionMode": "AutoPay",
        "SendInvoices": false,
        "CreditUnusedDays": true
      }
    },
    {
      "name": "Agreements",
      "Agreements": [
        {
          "Name": "Managed services",
          "StartDate": "2027-01-01",
          "Currency": "USD",
          "Properties": {
            "AgreementBillingTerms": { "CollectionMode": "Manual", "BillFrom": "2027-02-01" }
          }
        }
      ]
    }
  ]
}
```

Billing records don't travel: on another site, set `BillFrom` to the first day that site bills, or it may bill what this one did.
