---
sidebar_label: Contract to Cash
title: From a Proposal to the Payment
description: "How proposals, signatures, agreements, invoicing, bank debits and client sites work together: the features, the order to set them up, and five example workflows."
user_manual:
  - user-manual/use-cases/proposal-to-payment
  - user-manual/commerce/automate-agreements-and-payments
---

A services business sells a plan, gets it signed, bills it every month and collects the money. No single module does all of that. Each step below belongs to one module, and the next module picks up its result. This page shows how they fit, what to turn on, and which workflow events join them. The people who do the work read [Win a client and get paid every month](user-manual/use-cases/proposal-to-payment.md).

## The steps and who owns them

| Step | Module | What it hands over |
| --- | --- | --- |
| A company, its people and the deal | [Accounts](modules/accounts.md) and the [CRM](omnichannel/crm.md) | An account, the party every later record names |
| An offer with a monthly plan, hours and one-time work | [Proposals](modules/proposals.md), on Invoicing's estimates | A frozen offer with a link |
| Reminders while it isn't signed | [Follow-ups](modules/follow-ups.md) | Nothing: they stop when the client signs or declines |
| The signature on the proposal and the master agreement | [Signatures](modules/signatures.md) and [Waivers](modules/waivers.md) | The signed copy with its evidence |
| The contract: term, hours, renewal | [Agreements](modules/agreements.md) | An active agreement, balances of its hours |
| What it costs each period, and hours past the plan | [Agreement Billing](modules/agreements-invoicing.md) | Issued invoices, charged on their due date or collected by hand |
| The invoice and what is owed | [Invoicing](modules/invoicing.md) and [Transactions](modules/transactions.md) | A ledger entry, reminders, a receipt |
| Permission to charge an account | [Payment Authorizations](modules/payment-authorizations.md) | A signed authorization every charge is checked against |
| Money from a bank account | [Bank Debits](modules/bank-debits.md) and [ACH Origination](modules/ach-origination.md), on the [ACH library](modules/ach.md) | A bank file to send, and later a cleared or returned payment |
| Money back to a client | [Disbursements](modules/banking.md#disbursements-and-direct-deposit) | A credit in the next bank file |
| Work that uses the hours | [Tickets](modules/tickets/integrations.md#agreements) and [Time Tracker](modules/time-tracker.md) | Billable time |
| A site for the client | [Tenant Hierarchy](modules/tenant-hierarchy.md) | A child tenant that belongs to the account |

Nothing copies a number from one step to the next by hand: the proposal's recurring lines become the agreement's, the agreement's become the invoice's, and a payment settles the ledger entry the invoice posted.

## Turn on the features

Most features turn on what they need. **Proposals** brings Agreements, Agreement Billing, Invoicing with Estimates and Recurring, Signatures and Waivers. Add the rest as you need them:

| To | Turn on |
| --- | --- |
| Write and sign proposals | `CrestApps.OrchardCore.Proposals` |
| Remind clients who haven't signed | `CrestApps.OrchardCore.FollowUps` |
| Remind clients who owe money, and send receipts | `CrestApps.OrchardCore.Transactions.Notification`, `CrestApps.OrchardCore.Transactions.Receipts` |
| Let clients pay online, and keep a card for automatic payment | `CrestApps.OrchardCore.Checkout` with a [payment provider](modules/payments.md) |
| Let clients pay from a bank account | `CrestApps.OrchardCore.Checkout.BankDebits`, which brings Bank Debits, ACH Origination, Disbursements and Payment Authorizations |
| Let a client's people sign in and manage its billing | `CrestApps.OrchardCore.Accounts.Members` |
| Give an account a billing e-mail and a tax number | `CrestApps.OrchardCore.Accounts.B2B` |
| Take requests and count their time | `CrestApps.OrchardCore.Tickets`, `CrestApps.OrchardCore.Tickets.Portal` |
| Automate the steps below | `OrchardCore.Workflows`, `OrchardCore.Workflows.Timers`, `OrchardCore.Notifications`, `OrchardCore.Email` |
| Run a site for each client | `CrestApps.OrchardCore.TenantHierarchy.Platform` in the Default tenant |

:::note[The Default tenant can't be the parent]
Client sites belong to a parent tenant, and the Default tenant never is one. Run the business in a tenant of its own, and make that tenant a parent from the Default tenant ([how](user-manual/administration/tenant-hierarchy.md#make-a-tenant-a-parent)). That turns on `CrestApps.OrchardCore.TenantHierarchy.Parent` there. Do it before you set up the workflows, because their client site tasks exist only in a parent tenant.
:::

## Set it up in this order

Later steps refer to earlier ones, so a recipe should have them in this order as well.

1. **Money basics.** A payment term (step `PaymentTerms`), then `InvoicingSettings` and `TransactionReminderSettings` in the `Settings` step.
2. **The master agreement**, a waiver document that allows signing for someone else (step `WaiverDocuments`). Name it in `ProposalSettings.MasterAgreementDocumentId`.
3. **An agreement type for each plan** (step `AgreementTypes`): the monthly line, the included hours, the price of an hour past them, the term and what happens at its end.
4. **How agreements are collected**: `AgreementBillingSettings`.
5. **Bank debits**, when you use them: the business's bank account and its ACH originator, then the `BankDebitSettings` step. Never put account numbers in a recipe you keep.
6. **Desks and their time** (steps `TimeTracker`, then `TicketDesks`): an `Internal` desk for the team's own tasks, so onboarding and renewal tasks don't mix with client requests, and no client is e-mailed about them; and a desk for clients. Give each desk a Time Tracker stage in the property `TicketDeskTimeSettings`, or no time can be logged on its tickets ([more](modules/tickets/integrations.md)).
7. **The workflows.**

Two things a blank site lacks:

- **A site theme.** Clients see proposals, invoices and their account in it. Choose one under **Design** → **Themes**.
- **A request type for clients.** Clients open requests in **My account** only for ticket types that they may submit: set `CustomerSubmittable` in the settings of the type's `TicketPart`.

An agreement type for a plan with five hours a month, renewed for a year at 3 percent more:

```json
{
  "name": "AgreementTypes",
  "AgreementTypes": [
    {
      "Name": "Standard",
      "Kind": "RecurringService",
      "TermMonths": 12,
      "RoundingMinutes": 15,
      "Currency": "USD",
      "Entitlements": [
        { "Name": "Included hours", "Kind": "Hours", "Amount": 300, "Period": "Month", "OverageRate": 150 }
      ],
      "Additions": [
        { "Description": "Standard plan", "Quantity": 1, "UnitPrice": 800, "Frequency": "Month", "Timing": "Advance", "ProRata": "Daily" }
      ],
      "CoverageRules": [ { "Include": true } ],
      "RenewalPolicy": { "AutoRenew": true, "UpliftPercent": 3, "TermMonths": 12 }
    }
  ]
}
```

`Amount` of an `Hours` entitlement is in minutes. For a plan whose clients sign each new term, use `"ByProposal": true` instead of `"AutoRenew": true`.

:::warning[Without a coverage rule, the hours are never used]
An agreement counts only the work its rules cover. The rule above covers all work of the account, and each new agreement of the type starts with it. The page of an agreement type doesn't show these rules. For a type made there, add the rule on each agreement, on its **Coverage** card.
:::

## Example workflows

The **Contract to cash workflows** recipe (`ContractToCashWorkflows`, under **Tools** → **Recipes**) adds the five workflows below and one they share. The five are added turned off. The [User Manual](user-manual/commerce/automate-agreements-and-payments.md) shows an administrator how to check them and turn them on.

They use the events of each module instead of a scheduled search, so they start when something happens.

| Workflow | Starts on | Does |
| --- | --- | --- |
| Set up a client whose proposal was signed | **Proposal Converted** (`ProposalConvertedEvent`) | **Create Ticket** with the onboarding steps and a notification, then, when there is an agreement, **Create Child Tenant** and a notification of how that went. For a renewal: a notification |
| Chase a missing payment method | **Agreement Payment Setup Missing** (`AgreementPaymentSetupMissingEvent`) | A notification. **Check Agreement Payments** on each of three mornings. Still missing: an e-mail to the client, then a ticket |
| Suspend an agreement that stays overdue | **Agreement Overdue** (`AgreementOverdueEvent`) | After seven mornings, **Check Agreement Payments**. Overdue: **Change Agreement Status** (`Suspend`) and **Suspend Child Tenant**. A payment on its way: up to seven more mornings, then a notification. When **Agreement Payments Current** says it was paid: `Resume`, and **Resume Child Tenant** when no agreement of the account is overdue or suspended. When it wasn't paid, or something else suspended the agreement: a notification |
| Tell the client before an agreement ends | **Agreement Expiring** (`AgreementExpiringEvent`) | An e-mail to the client and a ticket |
| Offer more at 80 percent | **Agreement Threshold Reached** (`AgreementThresholdReachedEvent`) | An e-mail to the client, or a notification when it can't be sent |

### What the events carry

All agreement events have `AgreementId`, `Number`, `Name`, `Status`, `Kind`, `AccountId`, `StartDate`, `EndDate` and `VersionNumber` in `Workflow.Input`, and the agreement's id as their correlation id. **Agreement Overdue** adds `InvoiceId`, **Agreement Payments Current** adds `IsPaid`, and **Agreement Threshold Reached** adds `Percent`, of any allowance: hours, money or incidents. At 100 percent **Agreement Exhausted** starts instead. **Proposal Converted** has the client as a [party](modules/parties.md), such as `Account:4d33nzx1h8tcms96qw9qsjn9xj`, `AgreementId`, which is empty for a proposal of one-time work only, and `RenewsAgreementId` when the proposal renews an agreement.

The tenant tasks take a record as `Kind:Id`, and an account is a content item, so its owner reference is `Content:` and the same id:

```liquid
{{ Workflow.Input.Client | replace: 'Account:', 'Content:' }}
```

### Paid, or only no longer overdue

**Agreement Payments Current** starts whenever nothing is overdue any more. That is also so after an invoice is voided, revised, credited or written off, after its due date was moved, and after the agreement was canceled and credited. `IsPaid` is `true` only when money ended it. The example resumes a client only then.

Before a workflow acts on something it was told days ago, it should ask how things stand. **Check Agreement Payments** (`CheckAgreementPaymentsTask`) reads that by the same rules as the agreement's **Billing** card, and changes nothing:

| Look at | Outcomes |
| --- | --- |
| Overdue invoices (`Overdue`) | **Overdue**, **Payment on its way** (everything overdue has a payment that hasn't cleared), **Suspended** (nothing is overdue, but an agreement is suspended), **Clear**, **Failed** |
| The payment method (`PaymentMethod`) | **Missing**, **Clear** (there is one, or none is needed: collected by hand, ended or canceled), **Failed** |

With **All agreements of the account** ticked, the most pressing answer of all of them counts. **Failed** means that the agreement wasn't found.

### Wait for days, and stop when the client pays

A **Timer Event** fires at the times of its schedule. It can't say "in seven days", and a second pass over the same timer in one workflow doesn't wait again, because the timer keeps the moment it first started. The recipe therefore has a small workflow, **Wait until the next morning**: a **Started by Workflow Event** and a timer at 8 in the site's time zone. Each run is a new instance with a new timer.

The workflows that wait have this shape:

1. The event, then a **Fork Task** with two branches.
2. The first branch is a **For Loop Task** that counts mornings. Each pass runs **Wait until the next morning** with **Execute Workflow Task**, which waits for it to finish, and then an **If Else Task** looks whether the other branch set a property, such as `IsCurrent`. After the last morning, **Check Agreement Payments** looks again before anything is suspended.
3. The second branch is the event that ends the wait. The correlation id sends it only to the workflow of the same agreement. It sets the property, and undoes what the first branch did, if it did it.

A workflow that only has to stop when nothing is left to do needs no second branch: the one that chases a payment method asks **Check Agreement Payments** each morning, and ends when the answer isn't **Missing**.

To change the grace period, change the **To** value of the loop. Keep **Wait until the next morning** turned on: a workflow that waits needs it.

### What to know before you turn them on

- **Nothing starts for what is overdue already.** The events tell of a change, so an agreement that is overdue or misses a payment method before you turn a workflow on starts nothing. Find those in the **Receivables aging** report and on the **Billing** card of the agreements.
- **Agreement Overdue** is about invoices the agreement's billing made. The invoice for a proposal's one-time work or deposit, which is made as the proposal is signed, isn't one of them. To act on that one too, use **Invoice Overdue** from [Invoicing](modules/invoicing.md).
- An invoice with a payment on its way doesn't fall overdue: a bank debit takes days to clear. That is so for a part payment too, and what is left is overdue as soon as it clears. When an invoice is paid in parts, each part counts on its own. An invoice that was overdue already stays overdue until the money is there, because the bank can still return it. The example waits for such a payment before it suspends.
- **A debit is on its way for as long as nobody handles it.** It counts from the moment the client asks for it, in a bank file or not, and there is no time limit. Make a file from the waiting debits every banking day. The example tells the team after seven more mornings.
- **A payment can come back after it cleared.** A person can dispute a debit about 60 days long. The invoice is then owed again, **Agreement Overdue** starts again, and so does the grace period. It isn't charged automatically again: a person has it charged, or the client pays it.
- **Tasks are tickets.** No workflow task adds an activity to the [CRM](omnichannel/crm.md), so the examples open a ticket on a desk for the team. The ticket isn't linked to the account or the deal.
- **A missing payment method isn't a follow-up.** [Follow-ups](modules/follow-ups.md) reminds about unsigned proposals and has no kind for this, so its settings don't change when the client is reminded. The workflow waits three mornings and sends one e-mail.
- A suspended agreement isn't billed. With **Credit unused days** on, the days it was suspended are credited when it resumes. Turn that setting off if a client who didn't pay shouldn't get them back.
- **With that setting on, a suspended agreement's unpaid invoice isn't charged automatically**, because its amount may still go down. A client who adds a card or a bank account while suspended isn't charged by that. They pay the invoice with its link or in **My account**, or the team takes the payment.
- **Suspend Child Tenant** is set to every site of the account. An account with two agreements loses its sites when either one stays unpaid, and gets them back when none is overdue or suspended. Name the site in `TenantName` if that isn't what you want.
- **Resume Child Tenant** opens every site of the account that a workflow suspended, whichever workflow and for whatever reason: it tells only a person's suspension apart. Its output has the `SuspensionReason` of each site it opened. The example puts it in the notice when it opens a site for an agreement that it didn't suspend itself.
- **Create Child Tenant** makes one site for each run. For a second agreement of an account the address is taken, so the step fails and a notification says so. If the first site has another address than the example gives it, the second agreement makes a second site.
- A parent whose policy allows several setup recipes needs one named in `RecipeName` of **Create Child Tenant**. The example leaves it empty, which works with one.
- **Notify User** looks for the user name as it is kept, in capital letters. The examples write `{{ "admin" | upcase }}`, which works on every database. Without it, a database that tells capitals from small letters may find nobody, and the workflow goes on.
- **Resume Child Tenant** leaves a site that a person suspended as it is.
- With the Tenant Hierarchy off, the workflow editor shows its tasks as missing, and that branch of a workflow ends there. The tickets and notifications of the examples come before these steps, except those that say how the step went. Remove these steps if you don't run client sites.
- Agreements also notifies the account's manager at 80 and 100 percent of the hours and before the end, without a workflow (see [Agreements](modules/agreements.md)). That is the **Owner** on the account's team. An account without one has nobody to tell.
- An agreement task acts for the person whose action started the workflow, if they are signed in, and otherwise for the site. A client who pays online while signed in so resumes their own agreement; that needs no permission. A change that charges a customer for days before today does. Read [Workflow tasks](modules/agreements.md#workflow-tasks) before you give anyone else the right to edit workflows.

## See how it goes

| Question | Where |
| --- | --- |
| Who owes money, and for how long? | The **Receivables aging** report of [Invoicing](modules/invoicing.md) |
| Which clients are using up their hours? | **Agreement usage** and **Agreement burn-down**, under **Reports** → **Billing and usage** ([Agreements](modules/agreements.md)) |
| How many debits does the bank return? | **ACH return rates** ([ACH Origination](modules/ach-origination.md)) |
| What do the agreements bring in each month? | A design of your own in the Report Builder, on the data set **Agreement recurring lines** |

For the last one, keep the rows whose status is `Active` and add this formula, where `l` is the alias of the data set. A quarterly price counts for a third of it, a yearly price for a twelfth:

```text
SUM([l.CurrentQuantity] * [l.UnitPrice] / IF([l.Frequency] = 'Month', 1, IF([l.Frequency] = 'Quarter', 3, 12)))
```

Amounts aren't converted. If you bill in several currencies, group by `Currency` or filter on one. The data set has no first and last day of a line, so a line that ended, or that starts later than its agreement, counts as well.

A next term that is signed already is active before its first day, and so counts beside the term it follows. To leave it out, join **Agreement register** on the agreement and filter on its first day.

## What your attorney and your bank must check

The site keeps texts, signatures and proof. It doesn't know which law applies to you, and nothing in these pages is legal advice. The built-in texts are drafts.

Have an attorney review, before the first client signs:

| Text or rule | Where it is |
| --- | --- |
| The consent to sign and receive records electronically, and how the evidence is kept (in the United States the ESIGN Act and the state's version of UETA) | [Signatures](modules/signatures.md) |
| The master agreement and the terms of the proposal | [Waivers](modules/waivers.md), [Proposals](modules/proposals.md) |
| The authorizations to debit a bank account or charge a card, the copy the payer gets, and how long you keep them | [Payment Authorizations](modules/payment-authorizations.md) |
| Automatic renewal: what the client must be told before signing, the notice before each renewal and how they can stop it. Some states have their own rules for these evergreen terms | The renewal of the [agreement](modules/agreements.md), and the e-mail of the **Tell the client before an agreement ends** workflow |
| Suspending a client's service and site for an unpaid invoice, and late fees | The master agreement, and the workflow that suspends |

Confirm with the bank that takes your ACH files, or with an ACH adviser:

- which entry classes you may use, such as CCD for businesses, and PPD or WEB for people
- your limits, the prefunding or reserve it asks for, and that it accepts a test file from the site
- how many days pass before a debit counts as paid, for businesses and for people, who can dispute a debit for much longer
- how often and when a returned debit may be presented again, and its return rate limits
- what a notice of change does to the authorization
- account checks and fraud screening for debits authorized online, and the yearly Nacha rules audit

The full list for debits is in [Bank Debits](modules/bank-debits.md#what-your-bank-and-your-attorney-must-confirm).
