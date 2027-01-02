# Month-end billing golden fixture (WP13)

Written by an independent fixture agent, 2026-12-04, in task WP13-T00 (plan decision D-18), before any WP13 code exists. The implementing agent never edits these files; if a value looks wrong, stop and ask (guide 1.7). Plan M17 acceptance: "month-end for a fixture tenant with 3 accounts, 5 agreements and 400 entries posts the expected invoices with no item posted twice".

| File | Content |
| --- | --- |
| `input.json` | One case `month-end-2026-12`: the run's period, cut-off, accounts with grouping policies, stages, rate cards, agreements, 400 approved time entries and 20 approved expenses. |
| `expected-invoices.json` | The 7 draft invoices the run posts (202 lines). |
| `expected-summary.json` | Counts and totals: 249 billable items, 202 posted, 47 deferred by the cut-off. |

## How the files were made

Two Python 3.12.2 scripts (standard library only, `python -I`), kept in the fixture author's scratchpad (`<scratchpad>/psa/fixture-tools/billing/`), not in the repository. No CrestApps code was run.

- `generate_month_end.py` writes `input.json`. A 31-bit linear congruential generator (`s = (1103515245 s + 12345) mod 2^31`, seed 20261231, value `(s >> 8) mod n`) picks each entry's account (Acme 30%, Globex 40%, Initech 30%), stage (remote 45, onsite 25, after hours 10, internal 12, travel 8), work role (tech 6, eng 3, pm 1), day, local start (08:00-16:45 on workdays; 18:00-21:45 any day for after hours), minutes (15 to 240 in steps of 15) and charged-to agreement, and stamps the bill-rate snapshot from the rate cards. Entries `e1` and `e2` are fixed (the guide's worked example); four boundary entries are fixed (below); all other entries, boundary entries included, are numbered `e3`..`e400` in start order. Expenses are listed by hand.
- `compute_month_end.py` reads only `input.json` and writes the two expected files with the algorithm below (it shares no code with the generator; it re-resolves every rate snapshot from the cards and fails on a difference).
- `crosscheck_month_end.py` recomputes the grand totals per currency by value (all billable time at its rate, minus the value each entitlement covered, plus additions, milestones and rebilled expenses) and explains the only difference (0.04 USD) as the half-cent rounding of the 8 posted lines whose exact amount ends in 5 tenths of a cent.

## `input.json` schema (`cases[0].input`)

| Field | Meaning |
| --- | --- |
| `period {start, end}` | The month being billed (local dates, case time zone `America/New_York`). |
| `cutOffDate` | Items dated on or before it (local) are posted; later ones are deferred. 2026-12-28. |
| `accounts[] {id, currency, groupingPolicy}` | Bill-to accounts; `groupingPolicy` is `PerAgreement`, `PerProject` or `Combined` (the account's `IInvoiceGroupingPolicy` choice). |
| `stages[] {id, billable}` | Time Tracker stages; `billable` is the Billable category. |
| `rateCards[]` | `{id, scope (Default, Party:<account>, Agreement:<agreement>), currency, defaultRate, lines [{workRole?, stage?, kind Fixed or Multiplier, value}]}` as in the rates fixture. |
| `agreements[]` | `{id, account, kind, currency, start, end, roundingMinutes (all 0), entitlement {kind, amount, period} or null, usedBeforeRunMinutes / usedBeforeRunAmount (balance used before 1 December in the current period), expenseMarkupPercent, project?, rateCard?, milestones[] {id, name, amount, status (Pending, Billable), achieved}, additions[] {id, name, quantity, unitPrice, frequency, billing}, coverageNote?}`. |
| `timeEntries[]` | Approved entries: `{id, staff, account, start (instant), minutes, workRole, stage, stageBillable, chargedTo (agreement or null, decided when the time was logged), project, subject, billRate (the immutable rate snapshot taken at approval)}`. |
| `expenses[]` | Approved items: `{id, account, date, category, cost (money), billable, chargedTo, project}`. |

The data: Acme (USD, per agreement) has `agr-block` (a 2400-minute block with 60 minutes left on 1 December), `agr-fp` (fixed price on project `prj-acme-erp`, milestone ms-1 achieved 15 December, ms-3 achieved 30 December, ms-2 pending) and uncharged project work on `prj-acme-move`; Globex (USD, combined) has `agr-msp` (6000 minutes a month, two additions; after-hours work is excluded, so it was charged to nothing) and `agr-ret` (an 11800.00 monthly retainer billed as an addition, with its own rate card at 160.00 an hour); Initech (CAD, per project) has `agr-tm` (time and materials, 10% expense markup) with work on two projects and on tickets.

## Expected files

`expected-invoices.json` → `cases[0].expected.invoices[]`, ordered by bill-to, then group value (null last):

| Field | Meaning |
| --- | --- |
| `billTo`, `currency` | The account and the invoice currency. |
| `group` | `{policy}` plus `agreement` (PerAgreement) or `project` (PerProject); null value = items without one. |
| `lineCount`, `subtotal`, `total` | Lines, sum of line amounts; no tax is in scope, so `total` equals `subtotal`. |
| `lines[]` | `{source, kind (Addition, Milestone, Time, Expense), agreement, project, date (the item's local date), quantity, unitPrice, amount}`; quantity is a decimal string with 2 places (hours for time, a count otherwise); prices and amounts are 2-place strings in the invoice currency. |

`source` keys: `TimeEntry:<id>`, `Expense:<id>`, `Milestone:<agreement>/<milestone>`, `Addition:<agreement>/<addition>/<yyyy-mm>`. The guide's one-line worked example is the line of `TimeEntry:e2`: `{"source": "TimeEntry:e2", "quantity": "0.25", "unitPrice": "150.00", "amount": "37.50"}` (e1 uses 45 of the block's 60 minutes, e2 the last 15 of its 30).

`expected-summary.json` → `cases[0].expected`: `billableItems`, `posted`, `deferred`, `deferredSources` (sorted), `invoices`, `linesPosted` (= `posted`: no item is posted twice), `byKind {kind: {items, posted, deferred}}`, `postedTotalsByCurrency`, `deferredTotalsByCurrency`, `timeEntries {entriesTotal, nonBillableStageEntries, fixedPriceEntries, fullyCoveredEntries, partlyCoveredEntries, billedInFullEntries}`, `entitlementLeftAfterRun` (minutes or amount left per entitlement after all December items, deferred ones included).

## Rules (normative for this fixture)

1. **Rates.** Time is priced from the entry's `billRate` snapshot, never re-resolved at billing (plan M05 G, M13). The cards are included so the test can check the snapshots: agreement card, else party card, else the default card of the account's currency; a role line, else the card's default rate; a stage Multiplier line multiplies it.
2. **Time items.** An entry on a non-billable stage gives no item and draws nothing. An entry charged to a `FixedPrice` agreement gives no item (its price is in the milestones). An entry charged to an agreement with an `Hours` entitlement draws the remaining minutes, and an entry charged to one with a `Money` entitlement draws the remaining amount at its snapshot rate; draws happen per agreement in entry start order across the whole month (D rule 5), deferred entries included, and only the uncovered minutes become the item. Entries charged to `agr-tm` or to nothing are billed in full. `amount = minutes x rate / 60` rounded to the cent, midpoint away from zero.
3. **Other items.** Additions of the month are one item each, dated the period start (`quantity x unitPrice`). A milestone with status `Billable` is one item dated its achieved date. A billable expense is one item, `unitPrice = cost x (1 + agreement markup / 100)` rounded to the cent (markup 0 without an agreement); expenses charged to the fixed-price agreement are not billable.
4. **Cut-off.** An item's date is its local work date (time: the entry start in the case time zone; expense: its date; milestone: achieved; addition: period start). Dated on or before `cutOffDate` → posted; after → deferred (stays in the review queue).
5. **Grouping.** Posted items are grouped by bill-to account, currency and the account's policy key. Lines are ordered by kind (Addition, Milestone, Time, Expense), then start instant or date, then source.

## Interpretations

- **ME1.** Rounding is 0 on every agreement here, and every entry is a multiple of 15 minutes, so every time quantity is exact in 2 decimal places. (Rounding interplay belongs to `agreements/balances.json` and `time/`.)
- **ME2. Money entitlement split.** A retainer draw converts the remaining amount back to minutes at the entry's rate: covered minutes = remaining x 60 / rate. The retainer's card has one flat rate (160.00, after hours included), so the remaining amount is always a multiple of 40.00 and the split lands on whole quarter hours (`e321`: 75 minutes covered, 75 billed). Non-whole splits are out of scope of this fixture.
- **ME3.** Additions are billed in arrears for December and dated 1 December so the cut-off never defers them; automatic posting rules treat them like any approved item.
- **ME4.** The cut-off compares local dates: `e348` (23:30 local on 28 December, 04:30Z on the 29th) is posted; `e349` (00:15 local on 29 December) and `e400` (23:00 local on 31 December, 04:00Z on 1 January) are deferred; `e3` (00:30 local on 1 December, 05:30Z) belongs to December.
- **ME5.** Deferred items still draw their agreement in start order, because coverage and overage are decided at approval (WP08), not at posting.
- **ME6.** Uncharged items of a `PerAgreement` account form one invoice with `agreement: null`; items without a project of a `PerProject` account form one invoice with `project: null`.
- **ME7.** All 400 entries and 20 expenses are approved; review actions (adjust, non-billable, defer by hand) are not exercised here.
