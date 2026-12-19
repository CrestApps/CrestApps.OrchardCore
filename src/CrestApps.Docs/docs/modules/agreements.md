---
sidebar_label: Agreements
title: Agreements
user_manual: user-manual/administration/agreements
description: "The shared agreements building block: an agreement with an account (period, status, the hours it covers as a block or a monthly allowance, rounding), the usage providers modules register to count time spent under it, its balance, the observers told when it is about to end or passes 80% and 100% of its hours, the admin pages, the account tab, and the recipe and deployment step."
---

**Agreements** keeps the agreements you have with accounts, such as a support contract or a maintenance contract. One agreement can carry the terms of several modules at once: Work Orders' visit schedules and Tickets' service level sit on the same agreement, each module adding its own panel to the editor.

It is three projects:

| Project | Holds |
| --- | --- |
| `CrestApps.OrchardCore.Agreements.Abstractions` | `Agreement`, `AgreementHours`, `AgreementBalance`, `AgreementUsage`, `IAgreementUsageProvider`, `IAgreementBalanceService`, `IAgreementObserver`, `IAgreementManager`, `AgreementsPermissions`, `AgreementsConstants` |
| `CrestApps.OrchardCore.Agreements.Core` | The YesSql store and `AgreementIndex`, the numbering and rules (`AgreementHandler`), `AgreementBalanceService`, `AgreementLifecycle`, `AgreementPeriods`, `AddAgreementsCore()` |
| `CrestApps.OrchardCore.Agreements` | The **Agreements** feature: the admin list and editor, the account tab, the background task, the recipe and deployment step |

<YouTube video="agreements" title="Video overview of agreements: the list, adding an agreement, covered hours, the account page, copying and deleting, reports and warnings" />

## The agreement

| Value | Meaning |
| --- | --- |
| `Number` | SA-00042, from the locked `Agreements.Agreement` sequence |
| `Name`, `Notes` | What people call it, and notes for the people who work under it |
| `Status` | `Draft`, `Active`, `Paused`, `Expired`, `Canceled`. Only an active agreement in its period is in force (`IsInForceOn`) |
| `AccountId` | The account it is with |
| `StartDate`, `EndDate`, `TimeZoneId` | Its period, counted in its time zone; no end runs until it is canceled |
| `Hours` | `Kind` (`None`, `Block` used until it runs out, `MonthlyAllowance` each calendar month), `Hours`, and `RoundingMinutes` (0, 6, 15 or 30) each entry of time is rounded up to |
| `ExpiringNoticeDays` | How long before its end it is told to be about to end |
| `Properties` | The terms other modules keep on it |

The handler checks the name, the dates, the notice (0 to 365 days), the hours (more than none, at most 100,000, when it covers hours) and the rounding, for the editor and recipes alike. Only a draft can be deleted. A copy (**Copy as a draft**, `AgreementsController.InitializeClone`) starts as a draft with its source's terms and none of its history: no number, signature, notices, entitlement purchases or renewal chain (`Version` 1, no `ParentAgreementId` or `RenewedById`), its milestones back to `Pending` with no billable item, and without the Agreements Billing state (`AgreementBillingState`, the recurring plan), so activating the copy makes a plan of its own.

## Hours used and left

Modules that work under an agreement register an `IAgreementUsageProvider`, which lists the time spent under an agreement in a range (`AgreementUsage`: who, when, how long, on what). `IAgreementBalanceService.GetBalanceAsync` works out the period that holds a day (the agreement's whole period for a block, the calendar month in its time zone for an allowance), asks every provider, rounds each entry up and returns the `AgreementBalance`: covered, used, left, the overage past what is covered (billable: work goes on), the share used and the entries. `ListInForceAsync` finds the agreements of an account in force on a day.

## Life cycle

The **Agreements** background task (hourly) runs `AgreementLifecycle`: an active agreement past its end becomes `Expired`; one within its notice tells every `IAgreementObserver.OnExpiringAsync` once; and one whose used hours pass 80% and 100% of the period's cover tells `OnHoursUsedAsync` once for each, starting again each period (`HoursWarnings`).

## Pages

**Content** → **Agreements** in the admin menu (under Orchard's `content` menu item, with a copy of Orchard's `NavigationItemText-content.Id.cshtml` so a site without the Contents feature still shows its icon) lists the agreements (the admin list's List and Grid layouts) with their status and hours; the editor has the general values, the **Covered hours** panel with how the hours stand now, and the panels other modules add through display drivers on `Agreement`. The entitlements, coverage rules, recurring lines and milestones are lists edited with the shared `crestapps-repeater` (Resources): each row is drawn by one partial (`_AgreementEntitlementRow`, `_AgreementCoverageRow`, `_AgreementAdditionRow`, `_AgreementMilestoneRow`, with `AgreementRepeaterRows` giving it its `Rows[key]` prefix) for a saved row and for the template a new row comes from, so the editor draws no blank row; a row removed in the browser is not posted and goes, and a new row left empty is dropped on save. Each card posts its fields under a prefix of its own (`Agreement` for the general fields, `AgreementHours`, `AgreementEntitlements`, `AgreementCoverage`, `AgreementAdditions`, `AgreementLifecycle`), so their lists, all named `Rows` but the milestones, and the two `Kind` fields never mix. When a save is refused and the page comes back, each row is drawn under the key it was posted with (`AgreementRepeaterRows.ReadPostedKeysAsync` and `KeyOf`), so it shows, and posts again, its own values. The general card shows the status without posting it: the status moves only through the Lifecycle card (`IAgreementLifecycleService`). An account's page lists its agreements with the hours used, and links to a new agreement for it.

Agreements registers the record source `Agreement` (`AgreementsConstants.RecordKind`), so other modules pick an agreement with the `RecordPicker` view component, such as a project's **Agreement**. The picker searches agreement numbers and names, newest number first, and offers only the agreements of the accounts the user may see (`IAgreementAccessService`); each choice shows the number and name, with the status as its description.

Agreements registers the record source `Agreement` (`AgreementsConstants.RecordKind`), so other modules pick an agreement with the `RecordPicker` view component, such as a project's **Agreement**. The picker searches agreement numbers and names, newest number first, and offers only the agreements of the accounts the user may see (`IAgreementAccessService`); each choice shows the number and name, with the status as its description.

## Reports

With Reports on, two reports under **Reports** → **Billing and usage** need `ViewAgreements` (`AgreementReportsStartup`). Both read each active agreement with covered hours, or the one chosen in their **Agreement** filter, as of the last day of the chosen days (today at the latest), in the period that holds that day: the whole agreement for a block, the month for an allowance.

- **Agreement usage**: for each agreement, the hours covered, used, left and past the cover, the share used (colored from 80% and at 100%), and the day the hours ran out or, at the pace from the period's start, are expected to (`AgreementBurnDown.ProjectRunOut`); then where the hours went, by usage provider.
- **Agreement Burn-Down**: a line chart of the hours left at the end of each day of the period against an even pace through it (a period without an end has no even line), with a table of the days for the chosen agreement; without a choice, the six agreements that used the most of their hours (`AgreementBurnDown.Days`).

Tickets adds **Account health** (see [Tickets](./tickets/data-sets-and-reports.md#reports)).

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageAgreements` | Create, change, copy and delete agreements |
| `ViewAgreements` | See the agreements of every account and their hours (implied by the one above) |
| `ViewAccountAgreements` | See the agreements, and their hours, of the accounts whose account team names the user as owner or member: the list (read only), an account's Agreements tab and the register, amendments, balances and recurring lines data sets (implied by the one above). The accounts come from `IAccountScopeService` of the Account Team feature; `IAgreementAccessService` gives the scope |

## Recipe and deployment

The `Agreements` step creates or updates agreements by `ItemId`, with every value above and the `Properties` of other modules; the deployment step exports them all.

```json
{
  "name": "Agreements",
  "Agreements": [
    {
      "Name": "Gold support",
      "Status": "Active",
      "AccountId": "4d33nzx1h8tcms96qw9qsjn9xj",
      "StartDate": "2026-11-01",
      "TimeZoneId": "America/New_York",
      "Hours": { "Kind": "MonthlyAllowance", "Hours": 10, "RoundingMinutes": 15 }
    }
  ]
}
```

With Content Transfer on, the **Agreements** import target (`Agreements.Agreement`) loads agreements and their entitlements from a file, one row per entitlement, and activates each agreement it creates. See the [PSA migration toolkit](./psa-migration.md).

## Extending agreements

- Keep your module's terms in `Properties` (`agreement.Put(new MyTerms { ... })`) and add a display driver on `Agreement` for their editor.
- Register an `IAgreementUsageProvider` for the time your module spends under an agreement.
- Register an `IAgreementObserver` to act when an agreement is about to end or passes a share of its hours.
- Register an `IAgreementTermsValidator` to check your terms: the agreement's own rules call every validator, so the editor and recipes check the same set whichever feature carries the terms.

With Notifications on, `AgreementAccountManagerNotifier` sends the account's manager (`AccountTeamPart.OwnerStaffId`, through the staff directory, to their user) a notification when an agreement passes 80% and 100% of its hours and when it is about to end.

Tickets is a consumer: its terms are `TicketAgreementTerms` (the desks and ticket types it covers, the service-level policy of its tickets) with a **Tickets** panel, a new ticket takes the agreement that covers it, and its billable time counts against the hours (see [Tickets](./tickets/integrations.md#agreements)).

Work Orders is one consumer: its visit schedules are `WorkOrderAgreementTerms` with a **Visits** panel, and the billable labor of its completed work orders counts against the hours (see [Work Orders](./work-orders.md#service-agreements)).

## Kinds and types

An agreement has a `Kind`, one of the kinds registered with `AddAgreementKind` (`IAgreementKind`). Agreements registers seven: `RecurringService`, `BlockHours`, `Retainer`, `PerIncident`, `TimeAndMaterials`, `FixedPrice` and `Umbrella`. A kind nobody registered is refused; an agreement made before kinds has none. Only `Umbrella` changes how coverage ranks.

An `AgreementType` (**Content > Agreements > Types**, permission `ManageAgreementTypes`) is a template: kind, term in months, rounding, currency, entitlements and coverage rules. `IAgreementTypeService.NewFromTypeAsync` (and **Add agreement** on a type's row, `agreements/create?typeId=...`) copies the template onto a new agreement, with new entitlement ids; later changes to the type don't reach it. The `AgreementTypes` recipe and deployment steps carry types.

## Entitlements

`Agreement.Entitlements` lists what the agreement gives (`AgreementEntitlement`):

| Value | Meaning |
| --- | --- |
| `Kind` | `Hours` (amount in minutes), `Money` (in the agreement's `Currency`), `Incidents` (a count) or `Unlimited` (covered with no balance) |
| `Period` | `Term` (one block for the agreement), `Month`, `Quarter` or `Year` (calendar periods in the agreement's time zone; a clipped first or last period gets the full allowance) |
| `Rollover` | `Mode` `None`, `Carry` or `CarryCapped` (at most `CapPercent` of the allowance, rounded down to the unit), and `ExpiresAfterPeriods` (empty: a carried amount never expires while the agreement runs). Ignored for `Term` and `Unlimited` |
| `Purchases` | Top-ups, each valid from `From` to `To`; they never roll over |
| `TopUp` | The automatic top-up: a purchase of `Amount` valid `ValidMonths`, bought once per threshold and period when the share used passes `ThresholdPercent`, billed at `Price` |
| `OverageRate` | The price of an hour past what an Hours entitlement gives, for the Agreements Billing bridge |

The balance stays computed from usage at read time (decision D-06): `IAgreementBalanceService.GetEntitlementBalancesAsync` runs `EntitlementCalculator`, which draws each entry, in start order and after rounding (Hours and Unlimited only), from carried amounts (oldest first), then the period's allowance, then purchases valid on its day (earliest end first); the rest is overage. `AgreementUsage` carries a `Unit` (`Minutes`, `Money`, `Incidents`) and `Quantity`; an entry draws the entitlement it names (`EntitlementId`) or the first of its unit (time draws an Unlimited entitlement before an Hours one). Usage providers: Tickets reports billable ticket time (minutes) and one incident per ticket solved under an agreement with an Incidents entitlement; Invoicing Billing reports billable items charged to an agreement (`AgreementCharge` in the item's properties) as money; Work Orders reports labor.

An agreement without entitlements is read as one Hours entitlement from its earlier `Hours`. The resumable step `Agreements.EntitlementsFromHours` writes that entitlement beside the hours, compares the balance before and after of each agreement it migrated (now or on an earlier run: its one entitlement is still the copy of its hours, `AgreementEntitlementMapping.IsHoursCopy`) on the checked days from the agreement's start, keeps the report (`IAgreementShapeState`) and logs it. Agreements made with entitlements, such as from a type, agreements without hours, and agreements whose entitlements were changed since are not compared, so the step verifies on normal data. Until it verifies it runs again each minute; its observers hear about a run that wrote agreements or first found differences, not again about the same differences. `AgreementShapeReportNotifier` (an `IAgreementShapeReportObserver`, given each step's `AgreementShapeStepResult`) notifies administrators only when the step wrote agreements or found differences (`NeedsAttention`), in plain words; a step with nothing to do, such as on a new site, sends nothing. Until it has verified, an agreement whose entitlements are still the copy of its hours reads its hours (decision D-19); one whose entitlements were changed in the editor, which shows only the entitlements, reads them at once. The hours are never changed.

## Coverage

`Agreement.CoverageRules` lists `CoverageRule`s: `Include` (covers, or leaves out), `WorkRoleIds`, `TimeStageIds`, `SubjectFilters` (`Kind`, `Values`), `TimeWindow` (a Business Hours schedule, inside or outside its open hours), `SiteIds` and `RateCardId`. A rule matches when every list that names values holds the work's value. Subject filters are registered with `AddCoverageSubjectFilter` (`ICoverageSubjectFilter`): Agreements gives `RecordKind`; Tickets gives `Desk`, `TicketType` (compared without case) and `Category`.

`IAgreementCoverageService.ResolveAsync(CoverageRequest)` returns a `CoverageDecision` (`AgreementId`, `EntitlementId`, `RateCardId`, `Reason`). Among the account's active agreements in force on the work date with a matching include rule, it ranks non-umbrella first, then the most specific matching include rule (the number of criterion kinds it names), the earliest start, the account's default agreement (`IsAccountDefault`) and the lowest number; the first one no exclude rule matches wins. The reason is `no-agreement-in-force`, `not-covered`, `excluded-by-{id}`, `non-umbrella-first`, `most-specific`, `earliest-start`, `account-default`, `lowest-number` or `only-match`. A request without an account or work date is refused.

Tickets' `ITicketAgreementResolver` is an adapter of the coverage service for new tickets; time is still charged to the ticket's agreement when it is logged, and past usage never moves. Until the resumable step `Tickets.AgreementCoverageFromTerms` has written and verified each agreement's ticket terms as one include rule limited to tickets (with its desks and types), the terms are read as that rule. `AgreementCoverageIndex` (one row per criterion value) finds the agreements naming a work role, stage, subject value or rate card; a work role or rate card a rule names can't be deleted. Agreements is the Rates scope `Agreement`.

## Recurring lines and quantity sources

`Agreement.Additions` lists recurring lines (`AgreementAddition`): description, product, a fixed `Quantity` or a `QuantitySource`, `UnitPrice`, `UnitCost`, `Frequency` (`Month`, `Quarter`, `Year`), `Timing` (`Advance`, `Arrears`), `ProRata` (`None`, `Daily`) and optional `Start` and `End`. Quantity sources are registered with `AddAdditionQuantitySource` (`IAdditionQuantitySource`); Accounts registers `AccountContacts`, the number of the account's members, when Account Members is on. `AgreementAdditionCalculator` reads a quantity on the run day and computes a period's charge, whole or by its share of days. The Recurring Lines card shows only to users with `ViewAgreementFinancials`.

## Life cycle, renewals, amendments and top-ups

The states are `Draft`, `PendingSignature`, `Active`, `Paused` (shown as Suspended), `Expired`, `Canceled` and `Renewed`; `AgreementStates.Moves` is the `TransitionTable`. `IAgreementLifecycleService.ApplyAsync` activates, sends for signature, signs, suspends, resumes or cancels; cancelling records when (`CanceledUtc`) and keeps `EndDate`, the last day it was agreed to run. The **Agreement register** data set publishes both, and `ParentAgreementId` (**Renewal of**); the **Agreement recurring lines** data set publishes **Quantity today** (`CurrentQuantity`), the fixed quantity or what the line's quantity source gives today. `IAgreementRenewalService.RenewAsync` makes a new version (`Version`, `ParentAgreementId`, `RenewedById`) starting the day after the end, with the recurring lines' prices raised by the uplift (`RenewalPolicy`); an agreement is renewed once. An agreement renewed after its end becomes `Renewed` at once; an active one renewed before its end keeps `Active` (in force) until its end, so the account always has an agreement in force, and the background task marks it `Renewed` the day after. The background task renews agreements that renew on their own instead of expiring them. `IAgreementAmendmentService.AmendAsync` changes an agreement and keeps an `AgreementAmendment` (number, effective day, reason, changes, terms before and after); usage already counted never moves. `IAgreementTopUpService` buys top-ups by hand or once per threshold and period (`TopUpKey`), under a lock of the agreement; a registered `IAgreementTopUpCharger` charges it before it is granted. A top-up that can't be charged adds nothing: the command fails, an automatic top-up is not tried again in that period (its key is kept in `AgreementTopUpState`), and the failure is recorded as a payment issue when a payment issue recorder is on, otherwise the account manager is told.

Observers (`IAgreementObserver`) hear `OnStatusChangedAsync`, `OnRenewedAsync`, `OnAmendedAsync`, `OnThresholdReachedAsync` (each entitlement but the hours, at 80% and 100%), `OnToppedUpAsync`, `OnTopUpFailedAsync` and `OnMilestoneBillableAsync`, besides `OnExpiringAsync` and `OnHoursUsedAsync`.

## Agreements Billing

The feature `CrestApps.OrchardCore.Agreements.Billing` bridges to Invoicing (Recurring and Billing). `AgreementBillingService` keeps one recurring plan per frequency and timing of an agreement's recurring lines (`AgreementBillingState.RecurringPlans`, keyed `Month:Advance`, `Quarter:Arrears`...), so a monthly line is invoiced each month, a quarterly one on the first (or last) day of each calendar quarter and a yearly one on 1 January (or 31 December) only. It runs each plan with its lines' quantities read on the run day (a line whose source can't tell is left out of that run and logged), one due run at a time, with the lines set for that run's period, then sets them for the next run (which Invoicing's own task may make); each invoice line keeps the source `Agreement`, `{agreementId}:{lineId}`.

The first and last periods of an agreement are billed once, never twice and never left out (`AgreementAdditionCalculator.Charge`):

- A line with `ProRata` `Daily` bills its share of days of each part period: the agreement up to its end, its renewal from its start. An agreement ending 7 December bills 7/31 of December and its renewal from 8 December the other 24/31.
- A line with `ProRata` `None` bills a part period whole, once. When the agreement was renewed (its renewal is not cancelled) and ends before the period does, the period belongs to the renewal, in force for the rest of it: the renewal bills it whole and the agreement nothing. When the agreement had already invoiced that period before it was renewed, the renewal leaves it out and starts with the next period. An agreement that ends without a renewal bills its last part period whole.
- A renewal's plans start with the period its first day falls in, so the days after the agreement it renews are billed with no gap.
- A line billed in arrears bills the part period its agreement ends in on the agreement's last day: its plan has `RecurringPlan.RunsOnEndDate`, so it runs once more on its end date.

The plans follow the agreement's status whenever it is saved, whatever saved it: an active agreement's plans run (a paused plan is resumed from the next period, a plan that ended is replaced by a new one that starts after the last period billed); a suspended, draft or pending agreement's plans are paused; an expired or renewed agreement's plans make the invoices due within its term and then complete; a cancelled agreement's plans are cancelled, as is a plan whose lines were all removed. A plan belongs to the agreement it was made for (its `SourceType` `Agreement` and `SourceId`): a renewal or a copy that carries another agreement's plan ids gets plans of its own and never changes or bills through another's.

It posts the overage of closed Hours periods (at `OverageRate`), due milestones and top-ups as billable items whose ids are derived from their source, so each is made once. When an active agreement expires, is renewed or is cancelled, its last period counts as closed and its overage is posted then, because the hourly task reads only active agreements. It registers an `IEstimateConversionTarget` named `Agreement`: Invoicing runs it once per accepted estimate and section, and the section's recurring lines in the offer become a draft agreement's recurring lines at their frequency, at the price the customer accepted (less the line's own discount; the estimate's discounts apply to its one-time lines, as its recurring totals show), with their unit cost (a section whose heading starts with "Recurring" counts each of its lines as monthly) and an `IInvoiceGroupingPolicy` (billable items grouped by agreement). Its background task runs hourly.

## Health and profitability

Agreements gives Accounts two health signals: `AgreementConsumption` (full up to 80% of the most used entitlement's period, none at 130%) and `AgreementRenewal` (falling as an agreement that doesn't renew on its own nears its end, from 60 days). `AgreementProfitabilityCalculator` computes the profitability read model of a period: billed revenue by kind against time (each entry's cost rounded to the cent), expenses and parts, with the effective hourly rate and the margin.

## Workflows and data

With Workflows on, the events are Agreement Created, Updated, Deleted, Status Changed, Activated, Suspended, Expiring, Expired, Renewed, Amended, Threshold Reached, Exhausted, Topped Up and Milestone Billable, and Agreement Type Created, Updated and Deleted; the tasks are Change Agreement Status, Renew Agreement and Top Up Agreement. With Data Pipelines on, the **Agreements** data source has the agreement register, agreement types, amendments and entitlement balances (`ViewAgreements`), and the recurring lines (`ViewAgreementFinancials`). The **Agreement balances** data set has one row per entitlement of each active or paused agreement with its current period: allowance, carried in, from purchases, used, left, overage, expired and the percent used, computed by `IAgreementBalanceService` the same way as the agreement's Usage tab. The recipe and deployment steps are `Agreements`, `AgreementTypes` and `AgreementAmendments`.

## Audit Trail

With Orchard Core's Audit Trail on, the **Agreements** category records agreements added, changed and removed, each status change, renewal, amendment and top-up, as the person who made it.
