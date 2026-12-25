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
| The overage of a closed period of an hours entitlement | When the period closes, at the rate it closed with. One that closed without a rate is billed once a rate takes effect on its first day or earlier | `overage:{closed period id}` |
| Overage logged after the last period of an agreement that ended | When Agreements records it, at the rate of its period, on a line of its own | `overage:{late adjustment id}` |
| A milestone | When it is billable: on its due day, or when it is marked so | `milestone:{milestone}` |
| A top-up with a price | When it is bought, in the same transaction. Refused when the agreement is charged automatically and its account has no payment method; a card declined afterwards leaves its invoice unpaid, and the top-up stays | `topup:{purchase}` |

This module is the only one that bills the overage of an agreement. Time charged to an agreement that has hours, or covers without a limit, isn't offered to other invoices: the module registers an `IBillableCoverage` ([Invoicing](invoicing.md)) that leaves it out. A feature that bills time without a billable source must leave it out itself, or the customer pays twice.

Only time the agreement counts is covered: done from its first day to its last, in its time zone, and from the day its hours start (`From`). Time outside of that, or charged to a new agreement that is still a draft or waits for its signature, is offered to other invoices. Time done while it is suspended is covered, since it uses its hours. After a cancellation the day it was canceled is still covered and later days aren't. Time charged to an agreement that was renewed counts in the renewal, so the renewal's hours decide. While that renewal is still a draft or waits for its signature, its time is held: it is covered, and the card of the agreement that ended shows the hours as waiting. The renewal counts them once it is active; when it is canceled or deleted, they are offered to other invoices again.

Time logged, or let go by an invoice, too late for the agreement to count is offered to other invoices (`BillableCandidate.LoggedUtc`), and what a closed period or a late adjustment did count never is, so it is always in one of the two: more than 90 days after the end of an agreement whose hours don't go on in a renewal (`AgreementsConstants.LateWorkDays`), or, while they do go on, when its period ended more than 366 days before the first open one (`AgreementsConstants.LateUsageDays`).

The other way around, time that is on an invoice of its own, such as time billed before its agreement was active, uses none of the agreement's hours until that invoice lets it go. The same goes for a work order that was billed itself.

Hours past what is included stay the agreement's, also when there is no overage rate to bill them at: they aren't offered to other invoices. The card lists them, with why they aren't billed: no overage rate, or due before **Billed from**. A rate entered later doesn't bill the past: it goes for the periods that start on the day its amendment takes effect, or later. To bill the running period or earlier ones, make the amendment take effect earlier: enter a reason and **In effect from** on the **Lifecycle** card, with the rate or on its own after it, or call `IAgreementAmendmentService.AmendAsync` with an effective date. A rate of zero is a rate: those hours are free, and aren't listed.

A period that runs when the rate is entered, changed or removed closes with the rate it had on its first day (`AgreementOverageRates`). Hours that are new have the rate they came with, in the period they are added in too.

Money entitlements (retainers) show with **Invoicing Billing** on, which counts what is billed against them; with [Time Approval](time-approval.md), time posted under the agreement draws them at its rate. Without it they stay hidden, since nothing counts them.

### Once

Each agreement has an `AgreementBillingRecord` with one `AgreementBillingCharge` per billed thing, under its key. A charge and its draft invoice are saved in one transaction, and the record refuses to be saved from a copy someone else changed since. So whatever repeats (an observer told twice, two servers, the hourly run beside **Bill now**), only one transaction holding a charge can commit, and an invoice without its charge is never stored. A process that stops before the invoice is issued leaves a draft the next run issues.

A charge is let go when the draft invoice or draft credit note it is on is deleted, or the credit note is voided, and is billed or credited again on the next run. What a **void** invoice billed isn't billed again by itself: the card lists it with **Bill again** (`BillAgainAsync`), which bills what it asked for as it comes to now, once. A revision stands for the invoice it replaced.

The ids in the overage keys name the agreement and the entitlement, so agreements made from the same type, whose entitlements share their ids, are each billed their own.

The recurring plans are only the schedule: one per frequency and timing, under **Commerce** → **Recurring invoices**. The lines of a run come from the agreement, not from the plan, so losing or repeating a plan changes no charge.

### Amounts

Amounts are `decimal`, rounded to the currency's own precision, halves away from zero.

- **Prorated lines** (`ProRata` `Daily`) are billed by the day: the amount through a day is the period's amount times the days so far over the days of the period, rounded, and a part is the difference between two such amounts. The parts of a period always add up to the whole.
- **Other lines** are billed whole, once per period, however few days it covers, and are never credited. A period that runs past the end of a renewed agreement is billed by the renewal, when it bills the same line for that whole period. When it doesn't, because it has no such line, or bills it by the day or for another length of time, each of the two bills its own days.
- **Quantities** from a quantity source are read when the period is first billed and kept. While one can't be read, the line waits and the agreement's page says so.
- **Taxes** are those the line says (`TaxCategoryCode`, `TaxTreatment`), which a [proposal](proposals.md) writes as they were signed. Otherwise they follow the product the line sells: its tax category, or not taxable (`TaxationPart`). Recurring lines and top-ups are services.
- **Lines below zero** come off an invoice whose sum is above zero. An invoice of zero or less is never made: the discount waits for the next one.
- **Currency** is the agreement's own, and is fixed by its first charge. An older agreement with prices and no currency isn't billed, and its card says so: Invoicing's default currency is never taken for it. Changing it afterwards stops the billing with a message.

### From when

`BillFrom` is the day set on the agreement; else its start, when it started at most 31 days before its billing starts; else today. A renewal keeps the day of the agreement it renews.

It limits only an agreement that ran before it, whose start is earlier: what was due before the day isn't billed, and the card lists it (`AgreementBillingRecord.Skipped`). A milestone someone marked billable is billed anyway. A new agreement is billed for everything, such as a deposit due before its start.

What is due is decided by the site's day, in its time zone, whoever is signed in. An agreement that was there before this feature is found by the hourly run and billed from that day, by hand, whatever the settings say: nobody is charged without someone choosing it.

Turning the feature off loses nothing. Its plans wait, since a plan whose `Source` isn't registered never runs, and the first run after it is back on bills what came due, once.

### Changes

| What happens | What billing does |
| --- | --- |
| Suspended | The plans pause and nothing is billed. The day it is suspended isn't billed, the day it resumes is. The days off that were billed are credited once it resumes or is canceled, not before: until then nobody knows how many they are. Meanwhile an unpaid invoice with such days isn't charged automatically. One still suspended after its end stays that way: its last hours are billed once someone resumes or cancels it. One that is renewed late because it was suspended over its end isn't billed for the days off in the renewal either |
| Canceled or ended | The plans stop. What was due is still billed, and so is the overage of its last period when it closes |
| Amended | Each day is billed on the terms in effect that day, from the amendment's effective day. More of something inside a billed period is a charge for its days, less is a credit. While the agreement is collected automatically, a change that bills days before today charges the customer, so it needs **Issue invoices** and is refused without it: one that takes effect before today, and any other that makes days that are over come to more, such as a later end for an agreement that ended, an earlier start or **Billed from**, a milestone that was due, or fewer hours than were used already. So does a renewal of such an agreement that starts before today, and moving the end of one that renews on its own into the past, since the renewal then starts there. A suspended one is renewed once it is resumed, so it counts only when it ran on a day between that end and its suspension; an expired one isn't renewed on its own. So does putting an agreement in force that has days before today to bill: activating or signing a draft that started at most 31 days ago, was given an earlier **Billed from** or has a milestone that was due, and adding such an agreement as active. It is worked out from what the days before today come to with and without the change (`AgreementBillingReader.ReadPastAsync`), not from a list of fields. A period that is billed whole counts whole once a day of it is over, so another price for a running one needs the permission too. The hourly task that renews agreements needs none, however late it runs, and neither does a workflow or a recipe that runs with nobody signed in, such as the recipe a site is set up from (`AgreementChange.IsBySite`). A workflow that anyone can start must therefore check who calls it (see [Agreements](agreements.md#workflow-tasks)). An import is checked for whoever started it: a change is refused when they may not make it or are gone, and a new agreement then stays a draft, which the row's result says. After a change of a renewal, the agreements before it are looked at again too, for their share of a period they have in common |
| Another frequency or timing | Days that are billed stay with the one that billed them. The new one starts the day after, by the day until its next whole period |
| Renewed | The renewal has plans of its own from its first day. It is collected as the agreement it renews was, or by hand when that one was never billed here |
| Canceled with a renewal that hasn't started | Neither is billed any more |
| Expired, then given a later end | It goes on where it stopped: its plans run again, and only the days that weren't billed are |
| Hours removed | Their period closes at the change and its overage is billed at the rate it had |
| Work logged after a period closed | It is billed once, where Agreements counts it: with the next period, also when that is the first one of a renewal. After an agreement that wasn't renewed, each `AgreementLateAdjustment` is a line of its own; the agreement is looked at for as long as they are recorded, 90 days. A closed period and an adjustment keep their days, hours and rate, whatever the agreement's terms or time zone become |
| Work removed after a period closed | Nothing is given back by itself. Issue a credit note by hand on the invoice that billed the overage |
| Collected by hand from now on | Nothing is charged any more: scheduled charges are taken off, those of a payment schedule too, and drafts, invoices waiting for approval and revisions are issued without one. What can't be taken off is reported and tried on every run |
| Collected automatically from now on | Its open invoices are charged too, those issued by hand and those whose charge was taken off: at once when they are due already, scheduled otherwise. One whose charge someone took off stays without. A charge the ledger refused is tried again on the next run. An invoice whose reminders someone paused, on the invoice, on its transaction or for the whole customer (`PartyCollectionSettings.RemindersPaused`), because the customer disputes it or arranged to pay later, isn't charged and is listed on the card. It is sent to the customer once, if it wasn't yet, so that they have it and can pay it (see [Sending](#sending)); it is charged once the reminders are resumed. The same goes for any charge that is put back, part by part |
| A charge that is scheduled falls due | The agreement is looked at once more (`AgreementChargeHold`, an `ITransactionChargeHold` of [Transactions](transactions.md)), since billing may not have looked at it since it changed. It isn't charged while the agreement is collected by hand, bills another account or is gone, while a credit for days on the invoice is to come, or while reminders are paused. It waits: nothing failed and no retry is used up. When reminders are paused, the invoice is sent to the customer, once, if it wasn't yet. A charge that was sent to the payment provider before it was held can still take the money while it is held. One the provider never answered is followed, and repeated as the same payment, so that it is known whether it did; no other is made. |
| Someone has a draft charged by hand | With **Charge the customer's saved payment method** on, a draft that bills an agreement collected by hand, or someone else than the agreement does, isn't saved, and the page says why. A draft that had its charge when the agreement was switched loses it |
| Another account | Nothing is charged automatically any more, neither to the new account nor to the one before, until someone with **Issue invoices** chooses **Automatically** again: whoever may change the account may not have its card charged. The card says so (`AccountChangedUtc`). That choice goes only for invoices that bill the account the agreement has now. Scheduled charges of the account before are taken off; its open invoices stay open, are listed on the card, and are collected by hand. A draft or a renewal that gets another account is collected by hand too. Changing the account and choosing **Automatically** in the same save, or in the same import, is a choice for the new account (`AgreementBillingTerms.CollectionAccountId`) |
| An invoice is addressed to someone else | It is never charged automatically, nor is its revision |
| An invoice that lost its automatic charge is revised | Its payment was returned, it is collected again after it was written off, or someone canceled its scheduled charge. The revision never gets an automatic charge, nor does a revision of that one, and a draft made before that loses it (`AgreementRevisionCharge`). The editor refuses **Charge the customer's saved payment method** and says why; anything else that saves the draft leaves the charge off. The customer pays from the invoice or its share link, or staff record the payment |
| An invoice with days to credit is revised | The revision has no automatic charge until the days are credited, on a draft credit note of the revision. The draft of the invoice it replaces is deleted, since a void invoice can't be credited |

**Credits.** Days that were billed and no longer run go on a **draft** credit note of the invoice that billed them. What people credited of the same line before, on a credit note of their own, counts first, and only the rest is drafted. Someone reviews and issues it, and decides whether it lowers what is owed, is refunded or is kept as credit. Until then the invoice, if it is unpaid, isn't charged automatically; afterwards what is left of it is. An invoice that isn't issued yet, or that has another draft credit note, is credited once that is settled, and holds up no other.

Only an issued credit note gives something back. A draft that is deleted is made again on the next run while the days still don't run. With `CreditUnusedDays` off, there is no credit note and the days are waived. When days that were waived run after all, they aren't billed a second time.

## How it is collected

`AgreementBillingTerms`, stored in the agreement's `Properties`, has the `CollectionMode` and `BillFrom`. Without a mode, the agreement takes the settings' default when its billing starts.

| Mode | Plans | Invoices |
| --- | --- | --- |
| `Manual` | `Issue` | Issued, sent when the settings say so, never charged |
| `AutoPay` | `IssueAndCharge` | Issued and charged to the account's default payment method when they are due |

Invoices are billed to the account (`PartyRef` of kind `Account`), so only the account's own [payment methods](checkout.md) are charged, and the default is looked up at the charge.

When an agreement is charged automatically and its account has no default payment method, the record keeps since when (`PaymentSetupMissingSinceUtc`), observers are told once, and the agreement's page shows it with a link to the account's payment methods page. The page clears as soon as there is one. The record, the event and the charge of open invoices follow on the next hourly run or with **Bill now**. A payment method that has expired, or belongs to the provider's other mode, live or test, is none.

A charge that waited for a payment method, or was given up for want of one, is made once there is one. A charge someone took off by hand stays off. `OnPaymentSetupCompletedAsync` is only for a payment method that was added: when none is needed any more, because the agreement is collected by hand or is over, the message goes away and nobody is told.

### Sending

An invoice of an agreement collected by hand is sent when it is issued, when the settings say so, and one whose automatic charge is taken off or waits for paused reminders is sent then. So is a draft left for the account an agreement had before, when billing issues it: that account pays it by hand, however the agreement is collected now. One that somebody issued already is theirs to send. `AgreementBillingInvoice.SendOnUtc` says when it is sent next, and each billing run sends what is due:

- One with a payment in flight ([`IPaymentsInFlight`](transactions.md)), for the whole or for a part of its payment schedule, waits: the payment clears, or the invoice is sent on the next run after it fell through.
- One that couldn't be sent, such as while the mail server is down, is tried again after 1, 4, 12, 24 and 48 hours, and then left to people. Each failed try is in the log. One without an e-mail address is tried once, which tells staff of it.
- One that needs approval first is not sent by billing: whoever approves it sends it, as with Invoicing's own recurring plans.
- One that is paid, void or charged after all is no longer sent. An invoice someone sent isn't sent again.

## Pages

- **The agreement's Billing card** (`AgreementBillingDisplayDriver`): how it is collected and from when, and, with **View invoices**, the next invoice, the plans, the last five invoices, the open ones that aren't charged automatically because they bill another account, those that are charged once their paused reminders are resumed, the void ones with **Bill again**, what isn't billed and why, the hours that wait for a renewal, what is missing or overdue, and **Bill now**. **Bill now** and **Bill again** need **Manage agreements** and **Issue invoices**. So does changing how the agreement is collected or from when: without **Issue invoices** both are read only, and a posted change is left out with a warning. A copy of an agreement keeps neither: it starts on the site's default, as any new agreement does. A renewal keeps both.
  What a plan comes to is a price of the agreement, so it shows only with **View agreement prices, costs and profitability**; without it the card gives the day alone. Invoice totals show to whoever may view invoices.
- **Amendments** say what changed of the billing in words, such as "Collected: by hand → automatically" (`AgreementBillingPartDescriber`). None of it is an amount.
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

`AgreementBillingStart` gives `StartAsync` a mode and a first day. The mode wins over what the agreement says, and is written on the agreement when that says otherwise; the agreement's own first day wins over the one given. The activation may have issued an invoice by then: charges it scheduled are taken off or put back to match.

`IAgreementBillingService`:

| Member | What it does |
| --- | --- |
| `StartAsync(agreementId, start)` | Starts the billing of an agreement in force and brings it up to date. Repeating it bills nothing more |
| `SyncAsync(agreementId)` | Brings it up to date: plans, what is due, credits, payment |
| `BillAgainAsync(agreementId, invoiceId)` | Bills again what a void invoice asked for, once |
| `SyncDueAsync()` | Every agreement that needs it; the **Agreement billing** background task runs it hourly |
| `FindAsync(agreementId)` | The billing record, or `null` |

### What an agreement will be billed

`IAgreementBillingForecaster.ForecastAsync(agreement, until)` tells what an agreement comes to before it exists: each charge of its recurring lines until a day, and what a whole period of each line comes to, without tax, the tax and together. It asks the billing's own reader, invoice lines, taxes and calculator, so don't work these out a second time. It saves nothing, uses today's count for a counted line, and says in `Problems` why something can't be billed. Taxes are at today's rates.

`IAgreementBillingObserver` hears `OnPaymentSetupMissingAsync`, `OnPaymentSetupCompletedAsync`, `OnOverdueAsync` (with the invoice) and `OnPaymentsCurrentAsync` (nothing is overdue any more; `AgreementBillingRecord.OverdueEndedUnpaid` tells whether an invoice was voided, credited or written off, or got a later due date, instead of paid), each at least once, so do nothing the second time.

With **Workflows** on, they are the events **Agreement Payment Setup Missing**, **Agreement Payment Setup Completed**, **Agreement Overdue** and **Agreement Payments Current**. An invoice with a payment on its way (`IPaymentsInFlight`), such as a bank debit that hasn't cleared, doesn't fall overdue. As on the ledger, a part payment counts as well, and each part of a payment schedule needs its own. One that is overdue already stays so until the money arrives. A payment that is returned after it cleared makes the invoice owed again, so the agreement can be overdue again, however long after; so does a written-off invoice that is reinstated. An invoice that was settled and is owed again is never charged by itself: a charge that is still scheduled on it is taken off, one that was held or stopped before isn't put back, its `AutoCharge` is turned off, and a revision isn't charged either. With **Send invoices collected by hand** on, it is sent to the customer if it wasn't yet. No admin page charges it to the saved payment method again: the customer pays from the invoice or its share link, or staff record the payment. A charge that a module's code schedules on its transaction is made while the agreement is collected automatically; by hand, it is held and taken off. A part payment that is taken back has none of these effects: the invoice was never settled, and its scheduled charge stays.

**Agreement Payments Current** has `IsPaid`: `false` when an invoice that was overdue stopped being so without its money. When staff take an amount off and the client then pays the rest, it was paid. When taking the amount off is what settles the invoice, it wasn't. The task **Check Agreement Payments** (`CheckAgreementPaymentsTask`) tells a workflow how an agreement, or all agreements of its account, stand now: overdue, with a payment on its way, suspended or clear, or, for the payment method, missing or clear. It only reads, so it needs no permission. [From a proposal to the payment](../contract-to-cash.md#example-workflows) has workflows that use these events.

## With other features

- **Invoicing Estimates**: `AgreementEstimateConversionTarget` (`DraftAgreement`, `AgreementInvoicingConstants.DraftAgreementTarget`) turns the recurring lines of an accepted estimate's section into a draft agreement, once. A signed [proposal](proposals.md) uses the `Agreement` target instead, which makes the agreement as it was signed.
- **Invoicing Billing**: `AgreementInvoiceGroupingPolicy` lets a customer's billable items be posted on an invoice per agreement.
- **[Accounting Sync](accounting-sync.md)**: `AgreementPrepaidRevenueSource` says which billed charges are prepaid (the recurring lines of block-hours and retainer agreements, and top-ups) and what of them is earned as it is used.
- **[Projects](projects.md)**: Project Billing marks the agreement milestone a project milestone names as billable, and this module invoices it.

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
