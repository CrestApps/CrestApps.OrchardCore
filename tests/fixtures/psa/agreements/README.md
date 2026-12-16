# Agreements golden fixtures (WP06)

Written by an independent fixture agent, 2026-12-04, in task WP06-T00 (plan decision D-18), before any WP06 code exists. The implementing agent never edits these files; if a value looks wrong, stop and ask (guide 1.7).

| File | What it proves | Cases |
| --- | --- | --- |
| `coverage.json` | `IAgreementCoverageService` decisions (plan M09 C coverage rules; D rules 1-3 and 9; F `CoverageRequest`/`CoverageDecision`) | 65 |
| `balances.json` | Balance per entitlement: kinds, periods, purchases, rollover modes, carried-amount expiry, consumption order, period edges, rounding, overage split (M09 C; D rules 4, 5, 9) | 48 |
| `migration/` | Today's agreements, their balances by today's rules, the records the two resumable steps write, and the verification reports (M09 K; guide WP06-T03 and T05; D-19) | 1 data set, 12 agreements |
| `profitability.json` | Profitability read model: billed revenue against cost per agreement and period (M09 C) | 17 |

## How the expected values were obtained

Every expected value was derived by hand first, then recomputed by an independent Python tool that stops when the two disagree. The tools are not part of the repository; they were kept in the fixture author's scratchpad (`<scratchpad>/psa/fixture-tools/agreements/`) and are described here completely enough to rewrite them. Python 3.12.2, standard library only (`decimal`, `zoneinfo` with the IANA database), run with `python -I`. No CrestApps code was run.

- `coverage.py`: each case is written with its hand-derived decision; the engine implements the ranking of section 1 below and must reproduce every one (all 65 do).
- `balances.py`: each case is written with a hand-derived period table (and, where given, entry breakdown and purchase summary); the engine walks the periods as in section 2 and must reproduce them (all 48 do). Quantities are integers internally (minutes, incidents, cents).
- `migration.py`: holds today's agreements and usage; computes balances *before* with a line-by-line transcription of today's `AgreementBalanceService` and `AgreementPeriods` (read from `src/Core/CrestApps.OrchardCore.Agreements.Core` on 2026-12-03), balances *after* with a separately written implementation of the new rules on the written entitlements, coverage *before* with a transcription of `TicketAgreementResolver.FindForNewTicketAsync` and `TicketAgreementTerms.Covers`, and coverage *after* with `coverage.py`. Before and after balances agree for every check; every before-balance was also re-added by hand.
- `profitability.py`: hand values for every case, recomputed with `decimal` and `ROUND_HALF_UP` (midpoint away from zero).

Conventions are those of `../README.md`: pure dates `YYYY-MM-DD` in the case `timeZone`, instants ISO 8601 UTC, durations integer minutes, money `{"amount", "currency"}` with 2 places, midpoint away from zero.

---

## 1. `coverage.json`

### Input

| Field | Type | Meaning |
| --- | --- | --- |
| `account` | string or null | `CoverageRequest.AccountId`. |
| `workDate` | date or null | `CoverageRequest.WorkDate` (local, case time zone). |
| `workStart` | instant, optional | When the work started. Only time-window criteria read it (Interpretation C8); when given, its local date equals `workDate`. |
| `subject` | `"Kind:id"` | `CoverageRequest.Subject` as a `RecordRef` (`Ticket:t-1`, `Project:p-1`, `WorkOrder:wo-9`). |
| `desk`, `ticketType`, `category` | string, optional | The subject's values that the Tickets subject filters read (from the ticket). Absent for non-ticket subjects. |
| `workRole`, `stage`, `site` | string, optional | `WorkRoleId`, `TimeStageId`, `SiteId`. |
| `accountDefaultAgreement` | string, optional | The account's default agreement. |
| `schedules` | object, optional | Business Hours schedules by ID: `{"timeZone"?: IANA id (default: the case time zone), "days": {"Mon": [["09:00","17:00"]], ...}, "holidays": [dates]}`. Day keys `Mon`..`Sun`; intervals are local `[start, end)`. |
| `agreements[]` | array | The agreements the service can see. |
| `agreements[].id` | string | Agreement ID. |
| `agreements[].number` | string, optional | Agreement number (final tie-break). |
| `agreements[].account` | string, optional | Account; when absent it is the request's account. |
| `agreements[].kind` | string | One of the seven kinds; only `Umbrella` changes ranking. |
| `agreements[].status` | string, optional | `Draft`, `PendingSignature`, `Active`, `Suspended`, `Expired`, `Cancelled`, `Renewed` (plan M09 G); absent means `Active`. |
| `agreements[].start`, `end` | date; date or absent | First and last day; `end` absent = open-ended. |
| `agreements[].entitlements[]` | `{id, kind}`, optional | Entitlement IDs and kinds (`Hours`, `Money`, `Incidents`, `Unlimited`). |
| `agreements[].rules[]` | array | Coverage rules, below. |

A rule is `{"include": bool, ...criteria, "rateCard"?: string}`. Each criterion maps to `CoverageRule` (plan M09 E):

| Fixture criterion | Model |
| --- | --- |
| `workRoles` | `WorkRoleIds` |
| `stages` | `TimeStageIds` |
| `sites` | `SiteIds` |
| `desks` | `SubjectFilters[] {Kind: "Desk"}` (registered by Tickets) |
| `ticketTypes` | `SubjectFilters[] {Kind: "TicketType"}` (Tickets) |
| `categories` | `SubjectFilters[] {Kind: "Category"}` (Tickets) |
| `subjectKinds` | `SubjectFilters[] {Kind: "RecordKind"}`: matches the `Subject` record kind; registered by Agreements itself (Interpretation C13) |
| `timeWindow: {schedule, inside}` | `TimeWindow {HoursScheduleId, Inside}` |
| `rateCard` | `RateCardId` |

### Expected

`{"agreement": id or null, "entitlement": id or null, "rateCard": id or null, "reason": code}` (`CoverageDecision.AgreementId`, `EntitlementId`, `RateCardId`, `Reason`), or `{"error": code}`.

### Rules (normative for the implementer)

1. Refuse a request with no account (`account-required`) or no work date (`work-date-required`).
2. **In force:** the agreement's account is the request's, its status is `Active`, and `start <= workDate <= end` (end inclusive; no end = open).
3. **Rule match:** a rule matches when every criterion it constrains matches. An absent or empty list constrains nothing. A list matches when the request value is in it: ordinal comparison, except `ticketTypes` which ignores case (as `TicketAgreementTerms.Covers` does today). A request without the value never matches a list naming values. A time window converts `workStart` into the schedule's time zone; a schedule holiday is outside all day; otherwise the work is inside when its local `HH:MM` lies in `[start, end)` of an interval of that weekday; `inside: true` matches inside, `inside: false` outside.
4. **Specificity** of a rule = the number of criterion kinds it constrains (`workRoles`, `stages`, `desks`, `ticketTypes`, `categories`, `subjectKinds`, `sites`, `timeWindow`: 0 to 8); the number of values in a list does not count. An agreement's specificity is that of its most specific **matching include** rule.
5. **Candidate:** an agreement in force with at least one matching include rule. A candidate is **excluded** when any of its exclude rules matches.
6. **Rank** candidates (excluded or not) by: non-umbrella before umbrella; higher specificity; earlier `start`; the account's default agreement first; lower `number` (ordinal).
7. **Winner:** the first non-excluded candidate in rank order. None: `agreement` is null (the work is charged to nothing and billed at standard rates, D rule 3).
8. **Reason:**
   - `no-agreement-in-force`: no agreement of the account is in force on the work date.
   - `not-covered`: some are in force but none has a matching include rule.
   - `excluded-by-<id>`: an excluded candidate ranks above the winner (or every candidate is excluded); `<id>` is the best-ranked such candidate.
   - otherwise the first rank key on which the winner beats the runner-up (the next non-excluded candidate): `non-umbrella-first`, `most-specific`, `earliest-start`, `account-default`, `lowest-number`; `only-match` when the winner is the only non-excluded candidate.
9. **Entitlement:** the winner's first `Unlimited` entitlement in list order; else its first `Hours`; else first `Money`; else first `Incidents`; else null. An Unlimited entitlement covers with no balance (D rule 9).
10. **Rate card:** the `rateCard` of the winner's most specific matching include rule (the first in list order among equals); null when it has none.

### Interpretations

- **C1. Specificity** counts criterion kinds, not values (rule 4); exclude rules have no specificity.
- **C2.** An exclude rule matters only when an include rule of the same agreement matches; otherwise the agreement is just not covering (`exclude-without-include-is-not-covered`).
- **C3.** An agreement with no rules covers nothing. A single `{"include": true}` covers everything (as in the guide's worked example).
- **C4.** Only `Active` agreements are in force; the six other states are ignored. An `Active` agreement past its end date is ignored by the date test even before the expiry task changes its status.
- **C5. Umbrella last is absolute:** umbrellas rank after every covering non-umbrella agreement whatever their specificity ("umbrella agreements last", D rule 2); between umbrellas the other keys apply.
- **C6. The account default agreement is a tie-break, not a fallback:** D rule 2 places it after the start date. It is never chosen for work none of its include rules cover. (The task wording "default agreement fallback" is exercised by `default-not-covering-is-not-a-fallback`.)
- **C7.** The final tie-break is the agreement number, ordinal, as today's `ListInForceAsync` orders. Fixture IDs are mapped to random real IDs, so IDs are never a tie-break.
- **C8.** `CoverageRequest` in plan M09 F has no time of day; a time window needs one, so the request carries the work start instant. Without it a time-window criterion matches neither inside nor outside.
- **C9.** Ticket types compare without case, desks (and every other ID) ordinally, as `TicketAgreementTerms.Covers` does today.
- **C10.** Entitlement priority (rule 9) is Unlimited, Hours, Money, Incidents: time work draws Unlimited first because it consumes nothing.
- **C11.** The rate card comes only from include rules (rule 10).
- **C12.** `excluded-by-<id>` is reported only when the exclusion changed the outcome (an excluded candidate ranked above the winner): `lower-ranked-exclusion-does-not-matter`.
- **C13.** `subjectKinds` restricts a rule to subjects of a record kind (`Ticket`, `Project`, `WorkOrder`); it is needed so migrated ticket terms keep covering only tickets (see the migration).
- **C14.** A schedule may name its own time zone; otherwise the case time zone applies (`window-schedule-own-time-zone`). Daylight saving is applied through the IANA rules (`window-after-dst-change`).

---

## 2. `balances.json`

### Input

| Field | Type | Meaning |
| --- | --- | --- |
| `entitlement.kind` | `Hours`, `Money`, `Incidents`, `Unlimited` | |
| `entitlement.amount` | integer minutes (Hours), decimal string (Money), integer (Incidents); absent for Unlimited | Allowance per period, or the whole block for `Term`. |
| `entitlement.period` | `Term`, `Month`, `Quarter`, `Year` | |
| `entitlement.rollover` | `{mode, capPercent, expiresAfterPeriods}`, optional | `mode` `None` (default), `Carry`, `CarryCapped`; `capPercent` 1..100; `expiresAfterPeriods` integer >= 1 or null (never expires). |
| `entitlement.purchases[]` | `{id, amount, from, to}`, optional | Top-ups in the entitlement's unit, valid on local dates `from`..`to` inclusive. |
| `roundingMinutes` | 0, 6, 15, 30 | Per-entry rounding up, Hours and Unlimited only. |
| `start`, `end` | date, optional | The agreement's first and last day. |
| `through` | date, optional | The last day to report. |
| `usage[]` | array | `{id?, date | start, minutes | amount | incidents}`: `date` is a local pure date, `start` an instant; `minutes` (Hours, Unlimited), `amount` decimal string (Money), `incidents` integer (Incidents). |

### Expected

- `periods[]`, one row per period from the first to the last reported: `start` (the period's first day after clipping), `allowance` (null for Unlimited), `carriedIn` (total of every carried amount still available at the period's start, all origins), `used` (counted usage, after rounding), `fromCarried`, `fromAllowance`, `fromPurchases`, `carriedOut` (only this period's own unused allowance carried out; a carried amount keeps its origin and never carries again), `expired` (carried amounts that expire unused at the end of this period), `overage`. Hours and Unlimited values are integer minutes, Incidents integers, Money decimal strings. `used = fromCarried + fromAllowance + fromPurchases + overage` in every row.
- `purchases[]` (when the input has purchases): `{id, amount, used, left, expired}` as of the as-of day (below).
- `entries[]` (only when every usage item has an `id`): the counted entries in consumption order: `{id, period, counted, fromCarried, fromAllowance, fromPurchases, purchaseDraws: [{purchase, amount}], overage}`. Skipped entries (zero, negative, outside every period) are absent.
- Or `{"error": code}`.

### Rules

1. **Periods.** `Term`: one period from `start` (default: the earliest usage date) to `end` (open when absent). `Month`, `Quarter`, `Year`: calendar periods in the case time zone (quarters start in January, April, July, October), from the period holding `start` (default: the period of the earliest usage) through the period holding `through` (default: `end`, else the latest usage date); the first and last periods are clipped to `start` and `end`, and a clipped period still gets the full allowance (today's monthly allowance does the same; no pro rata).
2. **Usage date and order.** An entry counts in the period holding its local date (instants converted with the case time zone). Entries are consumed in start order; a date-only entry starts at local midnight. The fixtures never contain two entries with the same start.
3. **Counting.** Entries of zero or negative quantity are skipped (as today's balance service skips them). Hours and Unlimited minutes are rounded up per entry to `roundingMinutes` before counting (today's `AgreementPeriods.Round`: `ceil(round(minutes, 6) / r) * r`; 0 keeps the minutes). Money and Incidents are never rounded.
4. **Consumption order per entry:** carried amounts, oldest origin first; then the period's remaining allowance; then purchases valid on the entry's local date with something left, earliest `to` first (then earliest `from`, then input order); the rest is overage. Unlimited covers everything as `fromAllowance`.
5. **End of period.** `carriedOut` = 0 for `None`, `Term` and `Unlimited`, and for the agreement's last period when it has an end date; `Carry`: the unused allowance; `CarryCapped`: `min(unused, floor(allowance x capPercent / 100))` rounded down to the unit (minute, incident, cent). A carried amount from period *p* with `expiresAfterPeriods` *n* is usable in periods *p+1*..*p+n* and its remainder is `expired` at the end of *p+n*; with null it never expires while the agreement runs. At the end of the agreement's last period (with an end date) every remaining carried amount expires.
6. **Purchases** never roll over; they are valid only inside their dates. The purchase summary is taken as of the last day of the last reported period (for an open `Term`, `through`, else the latest usage date): a purchase whose `to` is before that day has its remainder in `expired`, otherwise in `left`.
7. **Errors:** `negative-amount` (entitlement or purchase), `invalid-rounding`, `cap-percent-required` (`CarryCapped` without a cap), `invalid-cap-percent` (outside 1..100), `invalid-expires-after-periods` (below 1), `invalid-purchase-range` (`to` before `from`).

### Interpretations

- **B1.** Month, Quarter and Year are calendar periods in the agreement's time zone, matching today's calendar-month allowance, not anniversary periods.
- **B2.** A clipped first or last period gets the full allowance (today's behaviour; the migration's balances must stay identical).
- **B3.** `carriedIn` is the total of all live carried amounts at the period start (several origins when `expiresAfterPeriods` > 1 or null); `expired` is reported in the period at whose end the amount expires.
- **B4.** The cap is rounded down to the unit (`carry-capped-fractional-cap`, `money-cap-rounds-down-to-cent`).
- **B5.** The agreement's last period carries nothing out and its carried amounts expire there (`final-period-carries-nothing`).
- **B6.** Rollover settings on `Term` or `Unlimited` are ignored, not refused (`term-ignores-rollover`, `unlimited-month-ignores-rollover`).
- **B7.** Zero and negative usage entries are skipped rather than refused, because the balance is computed from usage providers at read time (D-06) and today's service skips them; invalid *configuration* is refused (rule 7).
- **B8.** Purchases are drawn per entry by the entry's local date; a purchase that is not yet valid cannot cover earlier work (`purchase-not-yet-valid-and-expired`).
- **B9.** The guide's worked example is case 1 with the same values; its rows gain `fromPurchases: 0` because every row of this file carries that column.

---

## 3. `migration/`

Three files, each in the set's case shape with one case `today-agreements`:

- `input.json` → `input`: `nowUtc` (the clock), `agreements` (12 agreements in the JSON shape of today's `Agreements` recipe step: `ItemId`, `Number`, `Name`, `Status` (`Draft`, `Active`, `Paused`, `Expired`, `Canceled`), `AccountId`, `StartDate`, `EndDate`, `TimeZoneId` (null = UTC), `Hours {Kind (None, Block, MonthlyAllowance), Hours, RoundingMinutes}`, `ExpiringNoticeDays`, `ExpiringNotifiedUtc`, `HoursWarnings`, `Notes`, `CreatedUtc`, `ModifiedUtc`, `Properties` with Tickets' `TicketAgreementTerms {DeskIds, TicketTypes, ServiceLevelPolicyId}`); two agreements also carry `Entitlements` (and one `CoverageRules`) to model a run that was interrupted and resumed. `usage` maps each agreement ID to the `AgreementUsage` entries its usage providers report (`Source`, `SourceRef`, `Description`, `UserId`, `UserName`, `StartUtc`, `Minutes` as a double); the test serves them from a fake `IAgreementUsageProvider` that applies the requested `[fromUtc, toUtc)` range. `balanceChecks[] {agreement, date}`: the balances to compare (today's local date 2026-12-03 for all, and 2026-11-15 for monthly allowances). `coverageProbes[] {id, account, desk, ticketType}`: new-ticket lookups to compare.
- `expected-records.json` → `expected.agreements[]`, one per agreement after the first run: `entitlements` (the written `Entitlement`s without their `Id`, which is generated and not compared: `{Kind, Amount, Period, Rollover {Mode, CapPercent, ExpiresAfterPeriods}, Purchases}`, Amount in minutes), `roundingMinutes` (still `Hours.RoundingMinutes`), `coverageRules` (the `CoverageRule`s: `{Include, WorkRoleIds, TimeStageIds, SubjectFilters [{Kind, Values}], TimeWindow, SiteIds, RateCardId}`), `ticketAgreementTermsKept` (the terms stay in `Properties`, true when they existed), `hoursKept` (the unchanged `Hours`; old fields stay until a later release, D-19).
- `expected-report.json` → `expected.entitlements`, `expected.coverage` (first run) and `expected.entitlementsRerun`, `expected.coverageRerun` (a second run).

### Report fields

Entitlements step (`step: "AgreementEntitlementsFromHours"`):

| Field | Meaning |
| --- | --- |
| `agreementsRead` | Agreements the step visited. |
| `written`, `writtenIds` | Agreements that received an entitlement (Hours kind Block or MonthlyAllowance, `Entitlements` empty). |
| `skippedNoHours`, `skippedNoHoursIds` | Hours kind `None`: nothing written. |
| `skippedAlreadyMigrated`, `skippedAlreadyMigratedIds` | `Entitlements` already non-empty: left untouched. |
| `balanceChecks` | Number of balance comparisons: only the agreements the step migrated (their one entitlement is still the copy of their hours, written now or on an earlier run), only on days from their start. Agreements without hours (`agr-m08`, `agr-m09`) and agreements made with, or changed to, other entitlements are not compared. |
| `mismatches` | Comparisons whose before and after differ; must be 0. |
| `balances[]` | `{agreement, date, before, after, match}`; `before` is today's `GetBalanceAsync(agreement, date)` reading `Hours`, `after` the new balance service reading `Entitlements`; each `{periodStart, periodEnd (null = open block), coveredMinutes, usedMinutes, leftMinutes, overageMinutes}` or null when the agreement covers no hours. |

Coverage step (`step: "AgreementCoverageFromTicketTerms"`): `agreementsRead`; `written`/`writtenIds` (agreements with `TicketAgreementTerms` and no `CoverageRules`); `skippedNoTerms`/`skippedNoTermsIds`; `skippedAlreadyMigrated`/`skippedAlreadyMigratedIds` (`CoverageRules` already non-empty); `probeCount`; `coverageChanges` (probes whose agreement differs); `probes[] {probe, before, after, afterReason, changed}`, where `before` is today's `ITicketAgreementResolver.FindForNewTicketAsync(account, desk, type)` at `nowUtc` and `after` is `IAgreementCoverageService.ResolveAsync` with subject `Ticket:new`, the probe's desk and type, work date 2026-12-03, and the migrated rules (`afterReason` uses the reason codes of `coverage.json`). The re-run reports carry the counts only (no lists): nothing written, everything skipped as already migrated, the same `mismatches` (0) and `coverageChanges`.

### Interpretations

- **M1.** The entitlement written from `AgreementHours` is one `Hours` entitlement, `Amount = Hours x 60` minutes, `Period` `Term` for `Block` and `Month` for `MonthlyAllowance`, rollover `None`, no purchases. Kind `None` writes nothing. Agreements of every status are migrated.
- **M2.** `TicketAgreementTerms` become one include rule with `SubjectFilters`: always `RecordKind = [Ticket]` (so the agreement keeps covering only tickets, as today), plus `Desk = DeskIds` and `TicketType = TicketTypes` when non-empty, values copied as stored (ticket types keep their case; matching ignores it). `ServiceLevelPolicyId` is not a coverage concept and stays in the terms. An agreement without terms gets no rules (it covers nothing through the coverage service, as it covers no tickets today).
- **M3.** A step skips an agreement whose target list is already non-empty, which makes both steps resumable and a second run a no-op.
- **M4.** The new balance service keeps two details of today's: minutes are rounded to 6 decimals before rounding up (`agr-m01` has an entry of 30.0000004 minutes that counts 30 with 15-minute rounding), and an open-ended block counts usage that started before now + 1 minute (`agr-m04` has an entry the next day that is not counted).
- **M5. Coverage changes are reported, not hidden.** D rule 2 (most specific first) differs from today's selection (earliest start first among agreements whose terms cover). Probe `acme-hw-incident` therefore moves from `agr-m01` (terms for every desk, started first) to `agr-m02` (terms for `desk-hw`): `coverageChanges` is 1 by design. Existing tickets keep their `AgreementId`, so no logged time moves (D rule 1); only new tickets follow the new rule.
- **M6.** When the new coverage service evaluates migrated agreements, today's `Paused` reads as `Suspended` and `Canceled` as `Cancelled` (neither is in force); renaming the stored status is outside these two steps.

---

## 4. `profitability.json`

### Input

`agreement` (ID), `currency`, `period {start, end}` (inclusive dates), `revenue[] {id, kind (Addition, Milestone, Overage, Time, Expense, Part), date, amount (money, may be negative for a credit), billed}`, `time[] {id, date, minutes, costRate (money per hour, the entry's cost snapshot)}`, `expenses[] {id, date, cost (money)}`, `parts[] {id, date, quantity (decimal string), unitCost (money)}`.

### Expected

`revenue` (money), `revenueByKind` (money per kind, kinds with a non-zero total only), `cost`, `costByKind {time, expenses, parts}`, `grossProfit` (revenue - cost), `minutes` (time minutes in the period), `effectiveHourlyRate` (revenue / (minutes / 60), money, null when minutes is 0), `marginPercent` (decimal string, 2 places, `(revenue - cost) / revenue x 100`, null when revenue is 0); or `{"error": code}` (`invalid-period`, `currency-mismatch`, `negative-minutes`).

### Rules and interpretations

- **P1.** Only billed revenue counts; an item counts when its date is inside the period (both ends inclusive). Every billed line charged to the agreement is revenue whatever its source: the plan's three (additions, milestones, overage) plus billed time and rebilled expenses of time-and-materials work.
- **P2.** Time cost is rounded to the cent per entry (`minutes x costRate / 60`) before summing, as each entry's cost snapshot is a money value (`time-cost-rounded-per-entry`); a part line is `quantity x unitCost` rounded per line.
- **P3.** The effective hourly rate divides revenue by all time minutes in the period, covered or billed.
- **P4.** Rate and margin round to 2 places, midpoint away from zero, also for negative margins (`negative-margin-midpoint-away-from-zero`).
- **P5.** Every amount must be in the agreement's currency (conversion happens before this read model).

---

## Case index

### `coverage.json` (65 cases)

| ID | Description |
| --- | --- |
| `after-hours-excluded-falls-to-tm` | Guide worked example: the managed-services agreement covers the desk but excludes after-hours work, so the time falls to the time-and-materials agreement. |
| `single-catch-all` | One active agreement with a catch-all include rule covers the work. |
| `no-agreements` | An account with no agreements has nothing to charge. |
| `desk-not-covered` | The only agreement covers another desk. |
| `no-rules-covers-nothing` | An agreement with no coverage rules covers nothing (Interpretation 3). |
| `desk-rule-beats-catch-all` | A desk rule (specificity 1) beats an earlier catch-all (specificity 0). |
| `specificity-counts-kinds-not-values` | Three desks are one criterion kind; one desk plus one stage are two, so the second agreement is more specific. |
| `specificity-is-best-matching-rule` | An agreement's specificity is that of its most specific matching include rule. |
| `non-matching-rule-adds-no-specificity` | A more specific rule that does not match the work adds nothing; the agreement ranks by its catch-all. |
| `umbrella-last` | An umbrella agreement that started earlier still ranks after a covering non-umbrella agreement. |
| `umbrella-last-even-when-more-specific` | Umbrella agreements rank last before specificity is compared (Interpretation 5). |
| `umbrella-only` | When only an umbrella agreement covers the work it is chosen. |
| `umbrella-vs-umbrella-specificity` | Between two umbrellas the more specific one wins. |
| `earliest-start-tie-break` | Equal specificity: the agreement with the earliest start date wins. |
| `account-default-tie-break` | Equal specificity and start date: the account's default agreement wins. |
| `default-does-not-beat-earlier-start` | The default agreement only breaks ties of start date; an earlier start wins first. |
| `default-does-not-beat-specificity` | A more specific agreement beats the account's default. |
| `default-not-covering-is-not-a-fallback` | The default agreement is never chosen for work none of its include rules cover (Interpretation 6). |
| `default-not-covering-and-nothing-else` | Work no agreement covers stays uncharged even when the account has a default agreement. |
| `lowest-number-final-tie` | Equal on every rule and neither is the default: the lower agreement number wins (ordinal). |
| `excluded-falls-to-nothing` | The only covering agreement excludes the stage, so the work is charged to nothing (billed at standard rates). |
| `excluded-falls-to-next-of-three` | The most specific agreement excludes the work role; the next ranked covering agreement takes it. |
| `lower-ranked-exclusion-does-not-matter` | An agreement that is excluded but ranks below the winner does not change the reason. |
| `exclude-without-include-is-not-covered` | An exclude rule matters only when an include rule of the same agreement matches. |
| `exclude-by-work-role` | An include-all agreement excluding the project-manager role does not cover that role. |
| `any-exclude-rule-excludes` | Several exclude rules: any one matching excludes the agreement. |
| `include-work-role-match` | A work-role include rule covers that role. |
| `include-work-role-mismatch` | A work-role include rule does not cover another role. |
| `work-role-missing-on-request` | A request without a work role never matches a rule that names work roles. |
| `stage-include-list` | A stage include rule listing two stages covers either. |
| `ticket-type-case-insensitive` | Ticket types compare without case, as TicketAgreementTerms does today; desks compare ordinally. |
| `desk-case-sensitive` | Desk IDs compare ordinally (case-sensitive), so a differently cased desk ID does not match. |
| `category-filter-falls-to-catch-all` | A category rule for network issues does not cover a printing ticket; the catch-all T&M agreement does. |
| `category-filter-match` | A category rule covers a ticket of that category and outranks the catch-all. |
| `desk-filter-on-project-subject` | A project subject has no desk, so a desk rule cannot cover it. |
| `subject-kind-project` | A rule limited to project subjects covers project work. |
| `subject-kind-ticket-excludes-work-order` | A rule limited to tickets does not cover work-order work. |
| `inactive-statuses-ignored` | Draft, pending-signature, suspended, expired, cancelled and renewed agreements are ignored even when they started earlier. |
| `only-inactive-agreements` | An account whose agreements are all inactive has none in force. |
| `work-date-before-start` | Work the day before the agreement starts is not covered by it. |
| `work-date-on-start` | Work on the agreement's first day is covered. |
| `work-date-on-end` | Work on the agreement's last day is covered (the end date is inclusive). |
| `work-date-after-end-falls-to-next` | Work the day after an agreement's end falls to another agreement in force. |
| `other-account-ignored` | Another account's agreement never covers this account's work. |
| `after-hours-window-evening` | Wednesday 19:30 local is outside business hours: the managed agreement excludes it and the after-hours agreement covers it (ranked first anyway). |
| `after-hours-window-daytime` | Wednesday 10:00 local is inside business hours: only the managed agreement covers it. |
| `window-start-inclusive` | Work starting at exactly 09:00 local is inside the 09:00-17:00 window. |
| `window-end-exclusive` | Work starting at exactly 17:00 local is outside the 09:00-17:00 window. |
| `window-weekend` | Saturday 10:00 local is outside business hours. |
| `window-holiday` | A schedule holiday is outside business hours all day, even at 10:00 on a Friday. |
| `window-after-dst-change` | Monday 2026-11-02 13:30Z is 08:30 EST (outside); with the summer offset it would wrongly read 09:30. |
| `window-schedule-own-time-zone` | The schedule's own time zone applies: 15:30Z is 07:30 in Los Angeles, outside its 09:00-17:00 hours, although 10:30 in New York. |
| `window-unknown-without-start` | Without a work start instant a time-window criterion matches neither inside nor outside (Interpretation 8). |
| `site-rule-other-site` | A site rule for headquarters does not cover branch work; the catch-all does. |
| `site-rule-match` | A site rule covers work at that site and outranks the catch-all. |
| `site-missing-on-request` | A request without a site never matches a site rule. |
| `unlimited-entitlement-chosen` | An agreement with an Unlimited entitlement covers the work with no balance: the decision names the Unlimited entitlement. |
| `hours-entitlement-chosen` | Without Unlimited, the first Hours entitlement is named. |
| `money-entitlement-chosen` | A retainer with only a Money entitlement names it. |
| `incidents-entitlement-chosen` | A per-incident agreement names its Incidents entitlement. |
| `rate-card-from-best-rule` | The decision's rate card comes from the most specific matching include rule. |
| `rate-card-first-of-equal-rules` | Two equally specific matching rules: the rate card of the first in list order. |
| `umbrella-excluded-nothing-left` | The umbrella excludes the role and nothing else covers the work. |
| `missing-account-refused` | A request without an account is refused. |
| `missing-work-date-refused` | A request without a work date is refused. |

### `balances.json` (48 cases)

| ID | Description |
| --- | --- |
| `carry-capped-then-expire` | Guide worked example: monthly 600 minutes, CarryCapped 50%, carried amounts usable in the next period only, no rounding. |
| `month-none-overage-no-carry` | Rollover None (today's allowance): October overruns by 50; November's unused time does not carry. |
| `term-block-overage` | A 1200-minute block over the agreement term, used across three months, runs 90 minutes over. |
| `term-ignores-rollover` | Rollover never applies to a Term entitlement: Carry on a block carries nothing. |
| `unlimited-month-ignores-rollover` | Unlimited covers every minute with no balance; rollover settings are ignored; rounding still counts. |
| `unlimited-term` | An Unlimited term entitlement: everything is covered, never overage. |
| `carry-never-expires-accumulates` | Carry with no expiry: carried amounts accumulate, each keeps its origin, and the oldest is used first. |
| `carry-expires-after-one` | Carry with ExpiresAfterPeriods 1: an unused carried amount expires at the end of the next period. |
| `carry-expires-after-two` | Carry with ExpiresAfterPeriods 2: the January amount is usable in February and March, then expires; oldest origin is used first. |
| `carry-expires-after-two-unused` | ExpiresAfterPeriods 2 with nothing used: each carried amount expires at the end of its second following period. |
| `carry-capped-100` | CarryCapped 100% carries up to one full period's allowance. |
| `carry-capped-fractional-cap` | The cap rounds down to the whole unit: 50% of 125 minutes is 62. |
| `carry-capped-never-expires` | CarryCapped with no expiry keeps every capped amount until used. |
| `carry-nothing-after-overage` | A period that uses its whole allowance carries nothing out. |
| `quarter-calendar-carry` | Quarter periods are calendar quarters; the Q3 carry is used in Q4. |
| `year-period-carry-capped` | Year periods are calendar years; the cap is 10% of the yearly allowance. |
| `partial-first-month-full-allowance` | An agreement starting mid-month gets the full allowance in its first, clipped month (no pro rata, as today). |
| `final-period-carries-nothing` | The agreement's last period carries nothing out and its live carried amounts expire at the end date. |
| `empty-month-between` | A month with no usage still carries and expires amounts. |
| `rounding-6` | Each entry is rounded up to 6 minutes before it is counted: 1->6, 7->12, 12->12. |
| `rounding-15-per-entry-not-total` | Rounding is per entry: three 5-minute entries count 45, not 15. |
| `rounding-30-pushes-into-overage` | Rounding up to 30 makes the second entry straddle the balance: 31 counts 60, of which 30 is overage. |
| `rounding-0-keeps-minutes` | Rounding 0 counts minutes as they are. |
| `tz-month-edge-local-evening` | 23:30 local on 31 October (03:30Z on 1 November) counts in October. |
| `tz-dst-end-night` | DST ends 2026-11-01 06:00Z in New York: 03:59Z is 23:59 EDT on 31 October; 05:30Z (01:30 EDT) and 06:30Z (01:30 EST) are 1 November. |
| `tz-tokyo-next-month` | In Tokyo, 30 November 15:30Z is 00:30 on 1 December, so it counts in December. |
| `tz-los-angeles-year-edge` | In Los Angeles, 1 January 2027 07:30Z is 23:30 on 31 December 2026, so it counts in the 2026 yearly allowance. |
| `block-then-purchase-then-overage` | A block is used first, then a top-up purchase valid on the work date, then overage. |
| `purchases-earliest-expiry-first` | Of two valid purchases the one that expires first is used first, even though it was bought later. |
| `purchase-not-yet-valid-and-expired` | Usage before a purchase's first day cannot use it (overage); the purchase then expires unused. |
| `purchase-spans-periods` | A purchase valid across two months is partly used in each. |
| `consumption-order-full` | Within one period: carried amounts oldest first, then the allowance, then purchases, then overage. |
| `overage-split-in-start-order` | Usage listed out of order is consumed in entry start order, so the overage always falls on the latest entries. |
| `money-retainer-month` | A Money entitlement of 5000.00 a month: drawn by billed amounts; the excess is overage. |
| `money-carry-capped` | Money CarryCapped 33%: the cap is 33% of 1000.00 = 330.00; 412.35 unused carries 330.00. |
| `money-cap-rounds-down-to-cent` | The Money cap rounds down to the cent: 15% of 333.33 is 49.9995, capped at 49.99. |
| `incidents-month-carry` | Incidents: 5 a month, Carry expiring after one period. |
| `incidents-term-with-purchase` | A 10-incident block with a 5-incident top-up; rounding does not apply to incidents. |
| `zero-and-negative-usage-ignored` | Entries of zero or negative minutes are not counted (as today's balance service skips them). |
| `usage-before-start-ignored` | Usage dated before the agreement's first day is not counted in any period. |
| `refuse-negative-amount` | A negative entitlement amount is refused. |
| `refuse-negative-purchase` | A negative purchase amount is refused. |
| `refuse-invalid-rounding` | Rounding must be 0, 6, 15 or 30 minutes. |
| `refuse-cap-percent-missing` | CarryCapped needs a cap percent. |
| `refuse-cap-percent-over-100` | A cap above 100% is refused. |
| `refuse-cap-percent-zero` | A cap of 0% is refused (use rollover None). |
| `refuse-expires-after-zero` | ExpiresAfterPeriods must be at least 1 when given. |
| `refuse-purchase-range` | A purchase that ends before it starts is refused. |

### `profitability.json` (17 cases)

| ID | Description |
| --- | --- |
| `msp-month` | Managed-services month: additions and overage against time, an expense and parts. |
| `time-cost-rounded-per-entry` | Time cost is rounded to the cent per entry before summing: three 10-minute entries at 100.00/h cost 50.01. |
| `unbilled-milestone-excluded` | Only billed revenue counts: a milestone not billed yet adds nothing. |
| `period-boundaries-inclusive` | Items on the first and last day of the period count; the days before and after do not. |
| `fixed-price-loss` | A fixed-price milestone overrun by time gives a negative margin. |
| `no-revenue-margin-null` | No billed revenue: the margin is null; the effective rate is 0.00. |
| `no-time-rate-null` | No time in the period: the effective hourly rate is null. |
| `credit-reduces-revenue` | A billed credit (negative amount) reduces revenue of its kind. |
| `retainer-month` | Retainer: the monthly fee and the overage beyond it against the time cost. |
| `time-and-materials-cad` | A CAD time-and-materials agreement: billed time and rebilled expenses are revenue. |
| `quarter-period` | A quarter period sums three months of additions and time. |
| `margin-midpoint-away-from-zero` | A margin of exactly 12.495% rounds to 12.50. |
| `negative-margin-midpoint-away-from-zero` | A margin of exactly -12.505% rounds to -12.51. |
| `rate-and-part-midpoints` | The effective rate 50.005 rounds to 50.01 and a part line 2.5 x 13.33 = 33.325 rounds to 33.33. |
| `refuse-currency-mismatch` | An item in another currency than the agreement's is refused. |
| `refuse-invalid-period` | A period that ends before it starts is refused. |
| `refuse-negative-minutes` | A time entry with negative minutes is refused. |

### `migration/`

One case, `today-agreements`: agr-m01 monthly, rounding 15, terms for every desk; agr-m02 block with an end date, rounding 6, terms for desk-hw; agr-m03 monthly starting mid-month, rounding 0, terms for one desk and two types; agr-m04 open block, rounding 30, no terms, usage before its start and after now; agr-m05 monthly in America/Chicago with a lowercase ticket type; agr-m06 Paused; agr-m07 Expired block; agr-m08 Canceled with no hours but terms; agr-m09 Draft with nothing; agr-m10 monthly in UTC (null time zone); agr-m11 entitlements already written; agr-m12 entitlements and rules already written.
