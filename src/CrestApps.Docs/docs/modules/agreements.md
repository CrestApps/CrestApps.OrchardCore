---
sidebar_label: Agreements
title: Agreements
user_manual: user-manual/administration/agreements
description: "Agreements with accounts: periods, entitlements, coverage and balances, the usage modules count against them, renewals, and warnings before they end or run out."
---

**Agreements** keeps the agreements you have with accounts, such as a support contract or a maintenance contract. One agreement can carry the terms of several modules at once: Work Orders' visit schedules and Tickets' service level sit on the same agreement, each module adding its own panel to the editor.

It is three projects:

| Project | Holds |
| --- | --- |
| `CrestApps.OrchardCore.Agreements.Abstractions` | `Agreement`, `AgreementHours`, `AgreementBalance`, `AgreementUsage`, `IAgreementUsageProvider`, `IAgreementBalanceService`, `IAgreementObserver`, `IAgreementManager`, `AgreementsPermissions`, `AgreementsConstants` |
| `CrestApps.OrchardCore.Agreements.Core` | The YesSql store and `AgreementIndex`, the numbering and rules (`AgreementHandler`), `AgreementBalanceService`, `AgreementPeriods`, `AddAgreementsCore()` |
| `CrestApps.OrchardCore.Agreements` | The **Agreements** feature: the admin list and editor, the account tab, the background task, the recipe and deployment step |

<YouTube video="agreements" title="Video overview of agreements: the list, adding an agreement, covered hours, the account page, copying and deleting, reports and warnings" />

## The agreement

| Value | Meaning |
| --- | --- |
| `Number` | SA-00042, from the locked `Agreements.Agreement` sequence |
| `Name`, `Notes` | What people call it, and notes for the people who work under it |
| `Status` | `Draft`, `PendingSignature`, `Active`, `Paused`, `Expired`, `Canceled`, `Renewed`. Only an active agreement in its period is in force (`IsInForceOn`); `SignedUtc` records when it was signed |
| `AccountId` | The account it is with |
| `StartDate`, `EndDate`, `TimeZoneId` | Its period, counted in its time zone; no end runs until it is canceled. A new agreement gets the site's time zone, however it is made (`IAgreementManager.NewAsync`), unless it is given one; a renewal keeps the time zone of the agreement it renews, and a copy that of its source, or gets the site's when that has none. The days of an agreement without one, such as one a recipe gives `null`, are counted in UTC |
| `Hours` | `Kind` (`None`, `Block` used until it runs out, `MonthlyAllowance` each calendar month), `Hours`, and `RoundingMinutes` (0, 6, 15 or 30) each entry of time is rounded up to |
| `ExpiringNoticeDays` | How long before its end it is told to be about to end |
| `Properties` | The terms other modules keep on it |

The handler checks the name, the dates, the notice (0 to 365 days), the hours (more than none, at most 100,000, when it covers hours) and the rounding, for the editor and recipes alike. Only a draft can be deleted. A copy (**Copy as a draft**, `AgreementsController.InitializeClone`) starts as a draft with its source's terms and none of its history: no number, signature, notices, suspensions, closed periods, entitlement purchases or renewal chain (`VersionNumber` 1, no `ParentAgreementId` or `RenewedById`), and its milestones back to `Pending` with no billable item. A billing feature that keeps state in the agreement's `Properties` must not act on state it didn't make for that agreement (a copy carries its source's `Properties`).

## Hours used and left

Modules that work under an agreement register an `IAgreementUsageProvider`, which lists the time spent under an agreement in a range (`AgreementUsage`: who, when, how long, on what). `IAgreementBalanceService.GetBalanceAsync` works out the period that holds a day (the agreement's whole period for a block, the calendar month in its time zone for an allowance), asks every provider, rounds each entry up and returns the `AgreementBalance`: covered, used, left, the overage past what is covered (billable: work goes on), the share used and the entries. `ListInForceAsync` finds the agreements of an account in force on a day.

## Life cycle

The **Agreements** background task runs hourly, one agreement at a time under the agreement's lock: it closes the periods that are over (see [Closed periods](#closed-periods)); an active agreement past its end becomes `Expired`; one within its notice that isn't renewed yet tells every `IAgreementObserver.OnExpiringAsync` once, and again when its end changes; and one whose used hours pass 80% and 100% of the period's cover tells `OnHoursUsedAsync` once for each, starting again each period (`HoursWarnings`).

`Hours` is the earlier shape of an Hours entitlement, and the two never disagree. When a tool or a recipe changes `Hours` of an agreement whose entitlement is still the copy of them, the entitlement changes with them. When an agreement covers hours by entitlements of its own, a change of `Hours` alone is refused, and removing its last entitlement sets `Hours.Kind` to `None`, so the earlier hours never come back.

## Pages

**Content** → **Agreements** in the admin menu (under Orchard's `content` menu item, with a copy of Orchard's `NavigationItemText-content.Id.cshtml` so a site without the Contents feature still shows its icon) lists the agreements (the admin list's List and Grid layouts) with their status and hours; the editor has the general values, the **Covered hours** panel with how the hours stand now, and the panels other modules add through display drivers on `Agreement`. The entitlements, coverage rules, recurring lines and milestones are lists edited with the shared `crestapps-repeater` (Resources): each row is drawn by one partial (`_AgreementEntitlementRow`, `_AgreementCoverageRow`, `_AgreementAdditionRow`, `_AgreementMilestoneRow`, with `AgreementRepeaterRows` giving it its `Rows[key]` prefix) for a saved row and for the template a new row comes from, so the editor draws no blank row; a row removed in the browser is not posted and goes, and a new row left empty is dropped on save. Each card posts its fields under a prefix of its own (`Agreement` for the general fields, `AgreementHours`, `AgreementEntitlements`, `AgreementCoverage`, `AgreementAdditions`, `AgreementLifecycle`), so their lists, all named `Rows` but the milestones, and the two `Kind` fields never mix. When a save is refused and the page comes back, each row is drawn under the key it was posted with (`AgreementRepeaterRows.ReadPostedKeysAsync` and `KeyOf`), so it shows, and posts again, its own values. The general card shows the status without posting it: the status moves only through the Lifecycle card (`IAgreementLifecycleService`). An account's page lists its agreements with the hours used, and links to a new agreement for it.

Agreements registers the record source `Agreement` (`AgreementsConstants.RecordKind`), so other modules pick an agreement with the `RecordPicker` view component, such as a work record's agreement. The picker searches agreement numbers and names, newest number first, and offers only the agreements of the accounts the user may see (`IAgreementAccessService`); each choice shows the number and name, with the status as its description.

## Reports

With Reports on, two reports under **Reports** → **Billing and usage** need `ViewAgreements` (`AgreementReportsStartup`). Both read each active agreement with covered hours, or the one chosen in their **Agreement** filter, as of the last day of the chosen days (today at the latest), in the period that holds that day: the whole agreement for a block, the month for an allowance.

- **Agreement usage**: for each agreement, the hours covered, used, left and past the cover, the share used (colored from 80% and at 100%), and the day the hours ran out or, at the pace from the period's start, are expected to (`AgreementBurnDown.ProjectRunOut`); then where the hours went, by usage provider.
- **Agreement Burn-Down**: a line chart of the hours left at the end of each day of the period against an even pace through it (a period without an end has no even line), with a table of the days for the chosen agreement; without a choice, the six agreements that used the most of their hours (`AgreementBurnDown.Days`).

Tickets adds **Account health** (see [Tickets](tickets/data-sets-and-reports.md#reports)).

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageAgreements` | Create, change, copy and delete agreements |
| `ViewAgreements` | See the agreements of every account and their hours (implied by the one above) |
| `ViewAccountAgreements` | See the agreements, and their hours, of the accounts whose account team names the user as owner or member: the list (read only), an account's Agreements tab and the register, amendments, balances, recurring lines and milestones data sets (implied by the one above). The accounts come from `IAccountScopeService`, which the [Account Team](accounts.md) feature registers; without it, this permission shows no agreement. `IAgreementAccessService` gives the scope |
| `ManageAgreementTypes` | Add, change and delete agreement types |
| `RenewAgreements` | Renew an agreement (the **Renew** button and `IAgreementRenewalService`) |
| `ViewAgreementFinancials` | See prices and costs: the **Recurring lines** card and its data set, milestone amounts, overage rates and top-up prices, and what an amendment changed of them and of the terms other modules keep. Someone without it can still save the agreement: the prices it has are kept, and they can't add a milestone. The amount of a money entitlement isn't hidden, as it is what the agreement gives. Nor is the price per visit of a service agreement: it follows the [Work Orders](work-orders.md) permissions |

## Recipe and deployment

The `Agreements` step creates or updates agreements by `ItemId`, with every value above and the `Properties` of other modules; the deployment step exports them all.

An import over an agreement the site already has changes its terms, not what happened to it here: its status, signature and cancellation, suspensions, closed periods and late adjustments, purchases, versions and renewal, warnings, and the milestones that are billable or billed stay as they are. An export made before coverage rules gets the rules its ticket terms make.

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

With Content Transfer on, the **Agreements** import target (`Agreements.Agreement`) loads agreements and their entitlements from a file, one row per entitlement, and activates each agreement it creates. The `OverageRate` column, and a `Currency` other than the stored one of an agreement with prices, are used only when the person who uploaded the file has `ViewAgreementFinancials`. For anyone else the stored values stay, the rest of the row is imported, and the row's result says which columns were ignored. A recipe isn't filtered: running one needs the permission to import recipes, and it carries the whole agreement. See the [Professional services migration toolkit](professional-services-migration.md).

## Extending agreements

- Keep your module's terms in `Properties` (`agreement.Put(new MyTerms { ... })`) and add a display driver on `Agreement` for their editor.
- Register an `IAgreementUsageProvider` for the time your module spends under an agreement. Implement `ITimedAgreementUsageProvider` when the usage depends on the time it is, such as a timer still running: the balance gives you the one time it computes with. When your records keep the agreement they were made under, list them for `IAgreementVersionService.ListIdsAsync(agreement)` (the agreement and the versions before it), so work done after a renewal counts in the renewal. Set `AgreementUsage.EntryId` to the entry's own id, so an entry whose time or amount changes after its period closed is still known as the same. When your entries can be split, give each piece the id of the entry it was cut from (Time Tracker keeps it in `TimeEntry.OriginId`). Set `SourceRef` to the record the work was done on and `UserId` to who did it: work the same person logs again there, for the same day, takes the place of what was deleted.
- Register an `IAgreementPartPersonalData` with `AddAgreementPartPersonalData<T>()` when your part of the agreement holds a person's data, such as a contact: privacy requests ask it about the agreement and about the terms every amendment kept.
- Describe the changes of your part of the agreement with `AddAgreementPartDescriber<T>()` (`IAgreementPartDescriber`: the part's name in `Properties`, and `DescribeAsync(before, after)`, which gives texts such as "Collected: by hand → automatically"; mark one that tells an amount with `IsMoney`). Amendments then say what changed in those words. Return `false` from `IsCopied` when **Copy as a draft** must not take your part along; a renewal always does. `SettleAsync` brings your part in line with the rest of the agreement right before it is saved, by the editor, an import or a command, such as when the agreement gets another account. Implement `DescribeTermsAsync(agreement)` when your part promises or costs the customer something, such as visits with a price: a [proposal](proposals.md) shows its lines in what the client signs. Without a describer they only say that other terms changed; the data of a part is never shown. The Lifecycle card, the amendments data set, the Audit Trail and the `Changes` input of the **Agreement Amended** workflow event use the same text (`IAgreementAmendmentService.DescribeAsync`); the last two leave out prices and costs.
- Register an `IAgreementObserver` to act when an agreement is about to end or passes a share of its hours.
- Register an `IAgreementTermsValidator` to check your terms: the agreement's own rules call every validator, so the editor and recipes check the same set whichever feature carries the terms. `ValidateChangeAsync` checks a change of an agreement in force, or one that comes into force (activated, signed, added as active or renewed), by what it comes to: `AgreementChange` has the agreement before (`null` when it wasn't in force) and after, the day someone gave and who changes it, and `GetOutcomeAsync` gives both with their periods closed until today.

With Notifications on, `AgreementAccountManagerNotifier` sends the account's manager (`AccountTeamPart.OwnerStaffId`, through the staff directory, to their user) a notification when an agreement passes 80% and 100% of its hours and when it is about to end.

Tickets is a consumer: its terms are `TicketAgreementTerms` (the desks and ticket types it covers, the service-level policy of its tickets) with a **Tickets** panel, a new ticket takes the agreement that covers it, and its billable time counts against the hours (see [Tickets](tickets/integrations.md#agreements)).

Work Orders is one consumer: its visit schedules are `WorkOrderAgreementTerms` with a **Visits** panel, and the billable labor of its completed work orders counts against the hours (see [Work Orders](work-orders.md#service-agreements)).

## Kinds and types

An agreement has a `Kind`, one of the kinds registered with `AddAgreementKind` (`IAgreementKind`). Agreements registers seven: `RecurringService`, `BlockHours`, `Retainer`, `PerIncident`, `TimeAndMaterials`, `FixedPrice` and `Umbrella`. A kind nobody registered is refused; an agreement made before kinds has none. Only `Umbrella` changes how coverage ranks.

An `AgreementType` (**Content > Agreements > Types**, permission `ManageAgreementTypes`) is a template: kind, term in months, rounding, currency, entitlements and coverage rules. `IAgreementTypeService.NewFromTypeAsync` (and **Add agreement** on a type's row, `agreements/create?typeId=...`) copies the template onto a new agreement, with entitlement ids of its own; later changes to the type don't reach it. The `AgreementTypes` recipe and deployment steps carry types.

## Entitlements

`Agreement.Entitlements` lists what the agreement gives (`AgreementEntitlement`):

| Value | Meaning |
| --- | --- |
| `Kind` | `Hours` (amount in minutes), `Money` (in the agreement's `Currency`), `Incidents` (a count) or `Unlimited` (covered with no balance) |
| `Period` | `Term` (one block for the agreement), `Month`, `Quarter` or `Year` (calendar periods in the agreement's time zone; a clipped first or last period gets the full allowance) |
| `Rollover` | `Mode` `None`, `Carry` or `CarryCapped` (at most `CapPercent` of the allowance, rounded down to the unit), and `ExpiresAfterPeriods` (empty: a carried amount never expires while the agreement runs). Ignored for `Term` and `Unlimited` |
| `Purchases` | Top-ups, each valid from `From` to `To`; they never roll over |
| `TopUp` | The automatic top-up: a purchase of `Amount` valid `ValidMonths`, bought once per threshold and period when the share used passes `ThresholdPercent`, billed at `Price` |
| `OverageRate` | The price of an hour past what an Hours entitlement gives. Zero makes them free; `null` means that no price is agreed. Agreements keeps it as data and bills nothing: [Agreement Billing](agreements-invoicing.md) reads it |

`Agreement.Currency` is the currency of every amount of money it has. No setting of the site stands in for it, as each commerce feature has a default currency of its own. The agreement's rules (`IAgreementManager.ValidateAsync`, which the editor, imports, recipes, tools and lifecycle commands call) therefore require a three-letter code when an agreement has recurring lines, milestones, a Money entitlement, an overage rate, a top-up price or an amount in the terms of another module. That module gives its amounts with `IAgreementTermsValidator.GetAmounts`, as Work Orders does with the price of a visit. An agreement stored without one before that rule still opens and saves, and its editor says what is missing. It is refused only when a price is added or changed, or when it is sent for signature or activated. A renewal takes over what its agreement has, so one of an agreement without a currency has none either: a billing feature should check for it.

The currency says what each price is worth. Someone without `ViewAgreementFinancials` can set one that is missing, and change it while the agreement has no amounts. Once it has some, also when a new agreement got them from its type or from the agreement it copies, the editor shows the currency read-only to them, an import keeps the stored one and says so in the row's result, and the `saveServiceAgreement` AI tool refuses the change. The same goes for the currency of an agreement type. Code that changes an agreement for a person asks `AgreementEditorRules.CanChangeCurrency`. Recipes aren't filtered.

An entitlement added to an agreement in force counts from the start of the period it is added in (`From`, **Counts from** in the editor); empty counts from the agreement's start.

An open period is computed from usage when it is read: `IAgreementBalanceService.GetEntitlementBalancesAsync` runs `EntitlementCalculator`, which draws each entry, in start order and after rounding (Hours and Unlimited only; the pieces of a split entry together), from carried amounts (oldest first), then the period's allowance, then purchases valid on its day (earliest end first); the rest is overage. `AgreementUsage` carries a `Unit` (`Minutes`, `Money`, `Incidents`) and `Quantity`; an entry draws the entitlement it names (`EntitlementId`) or the first of its unit (time draws an Unlimited entitlement before an Hours one). Usage providers: Tickets reports billable ticket time (minutes) and one incident per ticket solved under an agreement with an Incidents entitlement, at the time it was first solved (a ticket solved again is no new incident); Work Orders reports labor. A money entitlement draws what a provider reports in the `Money` unit, such as billable items charged to the agreement (`AgreementCharge`), once a billing feature reports them.

### Closed periods

Three days after a period ends (`AgreementPeriodCloser.DaysForLateWork`, for time logged late), the background task closes it: an `AgreementClosedPeriod` on the agreement keeps the terms the period had and how it stood (allowance, carried in, purchased, used, overage, the overage rate, what each source gave). A closed period is never computed again, so nothing done to the agreement later changes it. Its overage rate is the one in effect on its first day (`AgreementOverageRates`): a rate that is entered, changed or removed goes for the periods that start on the day its amendment takes effect, or later.

- Its `Id` is `{agreement id}:{entitlement id}:{first day}` and never changes, so a billing feature can use it as an idempotency key.
- A change of terms closes the periods that are over with the terms they had, before it is saved. The period that is open takes the new terms from its start.
- An entitlement a change removes, or gives for another period, closes its open period at the change: the day before the one that replaces it counts from; yesterday, when another entitlement of its unit goes on; otherwise today. What it had left expires. Work logged later for the days of a removed entitlement counts nowhere.
- The change needs the usage of the periods it closes. When a usage provider can't give it, the change is refused with a validation error, and the provider's error is logged.
- A closed period keeps the moments it started and ended (`StartUtc`, `EndUtc`) by the time zone the agreement had. Usage belongs to it by those moments, so another time zone moves no usage in or out of it.
- `Counted` lists the entries it counted (`AgreementCountedUsage`: the provider, the entry's id, its reference, who did the work, when it started and the amount after rounding). An entry found later, in the same period or in another one, counts only by what it grew. Pieces of a split entry have one `EntryId` and are rounded together, in an open period too, so a split adds nothing.
- Work that was counted and is no longer there (an entry deleted, or made shorter) gives nothing back to the closed period. Only when the same person (`UserId`) logs work again on the same record (`SourceRef`), for the same day in the agreement's time zone, does the new entry use it up first, so that only what is beyond it counts. The entry must start on the original day: Tickets' **Log time** without a start time makes one that ends now, which counts again. Anything else that was removed stays counted and billed, and needs a credit note: work of someone else or of another day counts in full, as does work whose person isn't known. The period or late adjustment that counts the new entry then lists both: the new entry with its amount, and the earlier one with a negative amount, so the amounts still add up to what was used.
- The entries of a period are kept while late work can still change what counts. When a period closes, `Counted` of the periods of that entitlement that ended more than 366 days before it is dropped, except for the entries found again in a later period. Their totals and what each source gave stay. `Counted` is also empty (`null`) in periods closed before entries were kept. A period without it compares only its total, so an entry that moves out of it counts again.
- Usage logged for a period after it closed counts in the next open period. The entry says which period it was logged for (`EntitlementEntryBalance.LateForPeriod`, `EntitlementBalance.LateUsage`), and the closed period how much was counted later (`CountedLater`).
- An agreement that ended closes its last period on its last day (the day it was canceled, when it was) and is then done (`PeriodsSettled`). So does one that is suspended when it reaches its end; it stays `Paused`. One that expired and gets a later end, or none, is `Active` again (told as a status change), and its periods go on: in the month, quarter or year it ended in, it gives only what was left.
- Late usage of a renewed agreement counts in the first open period of its renewal, in the entitlement with the same id and kind. An entitlement the renewal no longer has takes no late usage: it gets a late adjustment, as below. `LateUsage` then names the earlier agreement's period.
- Without a renewal that goes on with the entitlement, late usage of an agreement that ended gets an `AgreementLateAdjustment` in `Agreement.LateAdjustments`: what the last period had left covers it first, and the rest is overage. Its `Id` is `{closed period id}:late:{number}`, its amount is always above zero, and it never changes; usage logged later still gets the next number. The background task records it for 90 days after the last day (`LateWorkUntil`) and tells `OnLateUsageAsync` once for each.
- Periods that ended before the site had the agreement, or before it was upgraded, are kept too, with `IsHistory`; observers aren't told of them. A renewal counts as here since the first version was, however late it was made.
- No period closes until the entitlements written from the earlier hours are verified, nor while a usage provider fails: the period waits.

### Upgrade from hours

An agreement without entitlements is read as one Hours entitlement from its earlier `Hours`. The resumable step `Agreements.EntitlementsFromHours` writes that entitlement beside the hours, compares the balance before and after of each agreement it migrated (now or on an earlier run: its one entitlement is still the copy of its hours, `AgreementEntitlementMapping.IsHoursCopy`) on the checked days from the agreement's start, keeps the report (`IAgreementShapeState`) and logs it. Agreements made with entitlements, such as from a type, agreements without hours, and agreements whose entitlements were changed since are not compared, so the step verifies on normal data. It works a page of 100 agreements at a time, reads the whole pass as of the time it started, stops after five minutes and goes on from where it was a minute later. The report keeps the counts and the balances that differ (the first 200). A pass that found differences is made again an hour later; its observers hear about a pass that wrote agreements or first found differences, not again about the same differences. `AgreementShapeReportNotifier` (an `IAgreementShapeReportObserver`, given each step's `AgreementShapeStepResult`) notifies administrators only when the step wrote agreements or found differences (`NeedsAttention`), in plain words; a step with nothing to do, such as on a new site, sends nothing. Until it has verified, an agreement whose entitlements are still the copy of its hours reads its hours (decision D-19); one whose entitlements were changed in the editor, which shows only the entitlements, reads them at once. The hours are never changed.

## Coverage

`Agreement.CoverageRules` lists `CoverageRule`s: `Include` (covers, or leaves out), `WorkRoleIds`, `TimeStageIds` (Time Tracker stages), `SubjectFilters` (`Kind`, `Values`), `TimeWindow` (a Business Hours schedule, inside or outside its open hours), `SiteIds` (the account's locations) and `RateCardId`. The editor offers `WorkRoleIds` and `RateCardId` with [Rates](rates.md) on, or for values a rule already has; a work role or rate card a rule names can't be deleted. Agreements is the Rates scope `Agreement`, so a rate card can be for one agreement. A rule matches when every list that names values holds the work's value. Subject filters are registered with `AddCoverageSubjectFilter` (`ICoverageSubjectFilter`): Agreements gives `RecordKind`; Tickets gives `Desk`, `TicketType` (compared without case) and `Category`.

`IAgreementCoverageService.ResolveAsync(CoverageRequest)` returns a `CoverageDecision` (`AgreementId`, `EntitlementId`, `RateCardId`, `Reason`). Among the account's active agreements in force on the work date with a matching include rule, it ranks non-umbrella first, then the most specific matching include rule (the number of criterion kinds it names), the earliest start, the account's default agreement (`IsAccountDefault`) and the lowest number; the first one no exclude rule matches wins. The reason is `no-agreement-in-force`, `not-covered`, `excluded-by-{id}`, `non-umbrella-first`, `most-specific`, `earliest-start`, `account-default`, `lowest-number` or `only-match`. A request without an account or work date is refused.

Tickets' `ITicketAgreementResolver` is an adapter of the coverage service for new tickets. Time is charged to the ticket's agreement when it is logged, or to the renewal in force on the entry's day when the agreement was renewed (`IAgreementVersionService.FindVersionAtAsync`), and past usage never moves. Until the resumable step `Tickets.AgreementCoverageFromTerms` has written and verified each agreement's ticket terms as one include rule limited to tickets (with its desks and types), a new ticket of an account with ticket terms takes the earliest agreement whose terms cover it, as before. The step saves the rules and reads them back in a scope of its own before it says so; when someone changed an agreement meanwhile, it runs again. From then on only the rules count: an agreement without rules covers nothing, whatever ticket terms it still has. `AgreementCoverageIndex` (one row per criterion value) finds the agreements naming a work role, stage, subject value or rate card.

## Recurring lines and quantity sources

`Agreement.Additions` lists recurring lines (`AgreementAddition`): description, product, a fixed `Quantity` or a `QuantitySource`, `UnitPrice`, `UnitCost`, how it is taxed when that isn't as its product is (`TaxCategoryCode`, `TaxTreatment`, `TaxTreatmentReason`), `Frequency` (`Month`, `Quarter`, `Year`), `Timing` (`Advance`, `Arrears`), `ProRata` (`None`, `Daily`) and optional `Start` and `End`. Quantity sources are registered with `AddAdditionQuantitySource` (`IAdditionQuantitySource`); Accounts registers `AccountContacts`, the number of the account's members, when Account Members is on. `AgreementAdditionCalculator` reads a quantity on the run day and computes a period's charge, whole or by its share of days; a line stops on the day the agreement is canceled. A line or entitlement imported without an `Id` gets one made from its description (its kind and name for an entitlement), and from a count when that repeats, so it is the same on each run of the recipe. One added in the editor or by code is always a new line, even when it says the same as one that was removed. The Recurring Lines card shows only to users with `ViewAgreementFinancials`. Agreements keeps the lines and computes their charges; it invoices nothing. [Agreement Billing](agreements-invoicing.md) turns them into invoices.

## Life cycle, renewals, amendments and top-ups

The states are `Draft`, `PendingSignature`, `Active`, `Paused` (shown as Suspended), `Expired`, `Canceled` and `Renewed`; `AgreementStates.Moves` is the `TransitionTable`. `IAgreementLifecycleService.ApplyAsync` activates, sends for signature, signs, suspends, resumes or cancels; cancelling records when (`CanceledUtc`) and keeps `EndDate`, the last day it was agreed to run. Canceling an agreement also cancels its renewal when that hasn't started, with a status change of its own; a renewal that started stays. Canceling only a renewal that hasn't started frees the agreement it renews (`RenewedById` is cleared): it can be renewed again. When it renews on its own, `RenewalPolicy.AutoRenew` is turned off too, as an amendment that says why, or the background task would only make the renewal again; staff can turn it back on. `AgreementCommandResult.NoLongerRenews` is that agreement. The **Change Agreement Status** task gives its id as the output `NoLongerRenewsId`, with a `Message`, and the `saveServiceAgreement` AI tool says it in the `note` of its result. `Suspensions` keeps when it was suspended and resumed. The **Agreement register** data set publishes both, and `ParentAgreementId` (**Renewal of**); the **Agreement recurring lines** data set publishes **Quantity today** (`CurrentQuantity`), the fixed quantity or what the line's quantity source gives today. `IAgreementRenewalService.RenewAsync` makes a new version (`VersionNumber`, `ParentAgreementId`, `RenewedById`) starting the day after the end, with the recurring lines' prices raised by the uplift (`RenewalPolicy`: a term of 1 to 120 months and an uplift of -100% to 100%); a renewal starts after the agreement it renews ends; an agreement is renewed once, and its end can't change after that. It runs the policy's months or, without them, as many months as the agreement ran when it ran whole months (a year renews to a year), otherwise as many days. Lines that ended with the agreement or before aren't repeated. An agreement renewed after its end becomes `Renewed` at once; an active one renewed before its end keeps `Active` (in force) until its end, so the account always has an agreement in force, and the background task marks it `Renewed` the day after. The background task renews agreements that renew on their own instead of expiring them. One whose `RenewalPolicy.ByProposal` is set never renews by itself: a feature that calls `AddAgreementRenewalByProposal()`, such as [Proposals](proposals.md), makes the proposal, and the editors offer the choice only when there is one. `PrepareRenewalAsync` works out the next version without saving it, and `RenewWithAsync` saves an agreed one, once, by its id. `AgreementType.RenewalPolicy` is what agreements made from the type start with. When someone changes the agreement at that moment (`AgreementCommandResult.CanRetry`), it stays active and the next run tries again; it expires only when it can't be renewed, which is logged with its reasons and, with Notifications on, told to the account manager (`OnRenewalFailedAsync`). A renewal made late because the agreement was suspended over its end keeps the suspension (`Suspensions`) when it reaches into the new term. `IAgreementAmendmentService.AmendAsync` changes an agreement and keeps an `AgreementAmendment` (number, effective day, reason, changes, terms before and after); usage already counted never moves. A change takes effect today, on the agreement's own clock, or earlier, and needs a reason; `AmendAsync` refuses a later day. To change something later, make the change on that day or put it in the renewal. Any other save that changes the terms of an agreement in force, such as the editor's, a tool's or a recipe's, leaves an amendment too, which says that no reason was given. Every command takes the agreement's lock and reads it again before it changes it, and the store refuses to save a copy someone else changed since it was read (`ConcurrencyException`). The editor posts which terms it was opened with, and refuses a save when they changed since, showing what was typed; what the background task keeps on the agreement, such as closed periods, refuses nothing. `IAgreementTopUpService` buys top-ups by hand or once per threshold and period (`TopUpKey`), under a lock of the agreement. `TopUpAsync` takes the id of the request, which becomes the purchase's id: the same request made again grants and charges nothing more, so a form posts one id and a workflow gives each top-up its own. A registered `IAgreementTopUpCharger` charges it before it is granted; without one, a top-up without a price is granted, and one with a price is refused. A top-up that can't be charged adds nothing: the command fails, an automatic top-up is not tried again in that period (its key is kept in `AgreementTopUpState`), and, with Notifications on, the account manager is told.

Observers (`IAgreementObserver`) hear `OnCreatedAsync`, `OnUpdatedAsync`, `OnStatusChangedAsync` (with the state before and after), `OnRenewedAsync`, `OnRenewalFailedAsync` (one that was to renew on its own expired instead, or the site couldn't send the [proposal](proposals.md) that renews it, also before its end), `OnAmendedAsync`, `OnPeriodClosedAsync`, `OnLateUsageAsync`, `OnThresholdReachedAsync` (each entitlement but the hours, at 80% and 100%), `OnToppedUpAsync`, `OnTopUpFailedAsync` and `OnMilestoneBillableAsync`, besides `OnExpiringAsync` and `OnHoursUsedAsync`.

### Workflow tasks

**Change Agreement Status**, **Renew Agreement** and **Top Up Agreement** may do what the user who is signed in may. With nobody signed in, as after a timer or an event, they act for the site, whose administrator made the workflow, and need no permission: with [Agreement Billing](agreements-invoicing.md), they can have a customer charged for days before today.

:::warning[Public workflows act for the site]
A workflow that anyone can start, such as one with a public URL, acts for the site too. Have it check who calls it, for example with a secret token in the request, before one of these tasks, and don't take the agreement's id from the request unchecked.
:::

### Notices

A notice (`AgreementNotice`) is saved in the change's own transaction and told right after it, to each observer in a scope of its own. An observer that throws doesn't stop the others: it alone is told again by the **Agreement notices** background task (every two minutes, after a growing wait), and so is a notice the site stopped before telling. So an observer hears of every change at least once: it must do nothing the second time, and it gets the agreement as it is when it is told, not as it was at the change.

## Health and profitability

Agreements gives Accounts two health signals: `AgreementConsumption` (full up to 80% of the most used entitlement's period, none at 130%) and `AgreementRenewal` (falling as an agreement that doesn't renew on its own nears its end, from 60 days).

`AgreementProfitabilityCalculator` (Agreements.Core) computes the profitability read model of a period: billed revenue by kind against time (each entry's cost rounded to the cent), expenses and parts, with the effective hourly rate and the margin. `AgreementProfitabilityService` reads its figures from the registered `IAgreementProfitabilitySource`s; callers check `ViewAgreementFinancials`. Agreements registers none; these modules do when they are on:

- **Agreement Billing**: what it invoiced, and with Invoicing Billing the items of billing review posted to an issued invoice. Neither counts what the other bills. A voided invoice brings in nothing, and what was credited is taken off.
- **Time Approval**: approved and posted time charged to the agreement, at the cost rate it was approved at.
- **Expenses**: approved expenses of the agreement, or of a project whose agreement it is.

A source gives each amount with its day and in its own currency; the service converts it to the agreement's currency at the rate of that day. With no rate the result is the `currency-mismatch` error, never a figure with an amount missing. Billed time and expenses count on the day of the work or expense, as their cost does; what Agreement Billing invoiced counts on the first day of the service, else on its due day.

## Extension points for billing

Agreements doesn't reference Invoicing, Transactions or any billing module. [Agreement Billing](agreements-invoicing.md) connects through these, as another billing feature can:

- `AddAgreementBilling(options => ...)`: says what it bills (`AgreementBillingOptions`). Until a feature sets `PricedTopUps`, `MoneyEntitlements` or `Milestones`, the editors hide those terms (a top-up's price; money amounts and retainers; milestones and fixed-price agreements), and an agreement or type that gains one, by a recipe too, is refused. What an agreement had already stays.
- `IAgreementObserver`: `OnCreatedAsync` (an agreement added, also one imported already active), `OnUpdatedAsync` (every save, by the editor, a recipe or a service), `OnStatusChangedAsync`, `OnRenewedAsync`, `OnRenewalFailedAsync`, `OnAmendedAsync`, `OnPeriodClosedAsync`, `OnLateUsageAsync`, `OnToppedUpAsync`, `OnTopUpFailedAsync` and `OnMilestoneBillableAsync`.
- `Agreement.ClosedPeriods` (`AgreementClosedPeriod`), what a period that is over gave and used, with an id that never changes, to bill its overage or to find a period an observer missed; and `Agreement.LateAdjustments`, to bill the overage of late work after the last one.
- `Agreement.Suspensions` and `CanceledUtc`, when it didn't run.
- `IAgreementTopUpCharger`: charges a top-up before it is granted.
- `IAgreementProfitabilitySource`: revenue and costs of an agreement's period.
- `IAdditionQuantitySource` and `AgreementAdditionCalculator`: the recurring lines' quantities and charges.
- `IAgreementMilestoneService.MarkAsync`: marks a milestone billable or billed, with the item that billed it. It leaves no amendment.
- The agreement's `Properties`, for the billing terms it keeps.

## Customer portal

`~/account/agreements` (`MyAgreementsController`, any signed-in user) lists the agreements of the accounts the user is a member of (`IPartyMembershipService`; the members come from Accounts' Account Members feature, and without it the page is empty), newest first, never a draft; `~/account/agreements/{id}` shows one with the balance of each entitlement in its current period. `AgreementPortalService` (Agreements.Core) builds the pages from portal models that carry only what a customer may read: no prices of recurring lines, costs or usage entries. An agreement of another account is not found (404).

## Workflows and data

With Workflows on, the events are Agreement Created, Updated, Deleted, Status Changed, Activated, Suspended, Expiring, Expired, Renewed, Amended, Threshold Reached, Exhausted, Topped Up and Milestone Billable, and Agreement Type Created, Updated and Deleted; the tasks are Change Agreement Status, Renew Agreement and Top Up Agreement. With Data Pipelines on, the **Agreements** data source has the agreement register, agreement types, amendments and entitlement balances (`ViewAgreements`), and the recurring lines (`ViewAgreementFinancials`). The **Agreement balances** data set has one row per entitlement of each active or paused agreement with its current period: allowance, carried in, from purchases, used, left, overage, expired and the percent used, computed by `IAgreementBalanceService` the same way as the agreement's Usage tab. The recipe and deployment steps are `Agreements`, `AgreementTypes` and `AgreementAmendments`.

## Audit Trail

With Orchard Core's Audit Trail on, the **Agreements** category records agreements added, changed and removed, each status change, renewal, amendment and top-up, as the person who made it.
