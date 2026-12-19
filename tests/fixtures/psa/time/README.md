# Time approval posting fixtures (`time/`)

Written by an independent fixture agent, 2026-12-03, for WP08-T00 (plan M13 rule 4, M09 business rules 4, 5 and 9; guide section 4.2 and WP08-T04). The agent that implements `ITimeEntryPostingService` does not edit these files; if a case looks wrong it stops and asks.

| File | Cases | Used by |
| --- | --- | --- |
| `approval-posting.json` | 34 | Posting golden test (WP08-T04); `Reapprove_NoDuplicates` |

## How the expected values were obtained

Every expected value was computed by hand and typed into the generator, `build_approval_posting.py` (Python 3.12.2, standard library: `decimal` with 50-digit precision and `ROUND_HALF_UP`, which rounds halves away from zero). The generator also holds an independent posting model written from the plan and the interpretations below; it recomputes every case (including each step of the action sequences) and refuses to write the file on any disagreement. No CrestApps code was run. The tool lives in the fixture author's scratchpad (`fixture-tools/time/build_approval_posting.py`), outside the repository.

The first case, `covered-overage-nonbillable`, is the guide's worked example: its `input` is copied verbatim (the shorthand form below) and its `billableItems` are the guide's; `rateSnapshots` is added because M13 rule 4 requires one per billable-stage entry.

## Case schema

### `input`

| Field | Type | Meaning |
| --- | --- | --- |
| `rate` | money | The bill rate the rate resolver returns at approval time (the `RateSnapshot.BillRate` taken for every entry without its own `rate` and without a snapshot from an earlier approval). |
| `agreements` | array | The agreements the entries are charged to, each `{id, entitlementKind, balanceMinutesLeft?, roundingMinutes}`. |
| `agreements[].entitlementKind` | `Hours`, `Unlimited` or `None` | `Hours`: a minutes balance; `Unlimited`: covered with no balance (M09 rule 9); `None`: the agreement has no time entitlement (for example time and materials), so every billable minute charged to it is billed. |
| `agreements[].balanceMinutesLeft` | integer minutes, `Hours` only | The balance of the period available to the case's entries before any of them is counted. A negative value (already in overage) counts as 0. |
| `agreements[].roundingMinutes` | 0, 6, 15 or 30 | The agreement's rounding: each entry charged to it is rounded **up** to a multiple of this before counting (M09 rule 4). 0 = none. Any other value is refused. |
| `balanceMinutesLeft` | integer minutes | Shorthand used only by the worked example: instead of `agreements`, one `Hours` agreement per distinct `chargedTo` value, with this balance and `roundingMinutes` 0. |
| `entries` | array | The period's time entries, in any order: `{id, start, minutes, stageBillable, chargedTo, source?, rate?}`. |
| `entries[].start` | instant (UTC) | Entry start; sets the counting order. |
| `entries[].minutes` | integer minutes | Logged duration. Must be greater than 0. |
| `entries[].stageBillable` | boolean | Whether the entry's stage has the Billable category (M13 rule 2). |
| `entries[].chargedTo` | string or `null` | The agreement set when the time was logged (`TimeEntry.ChargedTo`); `null` = no agreement. |
| `entries[].source` | string, optional | The entry's source reference, such as `Ticket:t-1` or `WorkOrder:wo-7`. Absent = a source other than a work order. |
| `entries[].rate` | money, optional | This entry's bill rate when it differs from `rate` (another work role). |
| `actions` | array, optional | When present the case is a sequence; see below. |

### `expected` (single approval)

| Field | Type | Meaning |
| --- | --- | --- |
| `billableItems` | array | `{entry, minutes, amount}` per entry with billable minutes, in entry start order. `minutes` = the billed (uncovered or overage) minutes after rounding; `amount` = `minutes / 60 × billRate`, rounded per item to 2 places, midpoint away from zero. One item at most per entry (keyed by entry ID). |
| `rateSnapshots` | array | `{entry, billRate}` for every billable-stage entry that is not work-order time, covered or not, in entry start order. |

or `{"error": "<code>"}`: `invalid-minutes` (an entry of 0 or fewer minutes) or `invalid-rounding`.

### Sequences (`actions`)

The case starts with the period open and no snapshots. Actions, applied in order:

| Action | Fields | Effect |
| --- | --- | --- |
| `approve` | `rate`? | Approves the period and posts it. `rate`, when given, replaces the case's `rate` for entries that have no snapshot yet (the resolver's answer at this approval). Refused with `already-approved` when the period is approved. |
| `recall` | | Returns the period to open: entries unlock, its billable items are withdrawn, snapshots are kept. Refused with `not-approved` when it is not approved, and with `already-invoiced` once an item is on an invoice. |
| `editEntry` | `entry`, `minutes` | Changes an entry's minutes. Refused with `entry-locked` while the period is approved (M13 rule 1). |
| `addEntry` | `entry` | Adds an entry (same shape as `entries[]`). Refused with `entry-locked` while approved. |
| `invoice` | | Marks the current billable items as placed on an invoice (stands in for Invoicing posting them). |
| `repost` | | Runs the posting service again for the approved period (a retry). Must change nothing. |

`expected.steps` has one object per action, in order: `{action, billableItems, rateSnapshots}` = the complete **current** set after the action (not a delta), or `{action, error}` when the action is refused, in which case nothing changes.

## Interpretations

1. **Counting order (M09 rule 5).** Entries are counted against their agreement's balance in ascending start instant (UTC), ties broken by ordinal comparison of the entry ID. The test must create the entries with the fixture IDs as their IDs, or with IDs that sort in the same ordinal order. Ordering is by instant, never by local clock time (`dst-repeated-hour-ordered-by-instant`).
2. **Split.** For an entry charged to an `Hours` agreement: `rounded = roundUp(minutes, roundingMinutes)`, `covered = min(left, rounded)`, `left -= covered`, overage = `rounded − covered`. An item is created only when the billed minutes are greater than 0.
3. **What consumes the balance.** Only billable-stage entries that are not work-order time. A non-billable entry charged to an agreement uses nothing (as `TicketAgreementUsageProvider` counts only billed stages today) and gets no snapshot.
4. **Rounding** is the agreement's and applies only to entries charged to it (any entitlement kind), before counting; billed minutes are the rounded ones. Entries charged to no agreement are billed as logged.
5. **Work-order time** (`source` starting with `WorkOrder:`) is skipped entirely, billable or not, charged or not: no snapshot, no item, no balance used (Work Orders bills its labor through `IWorkOrderBilling`).
6. **Uncharged billable time** is billed in full; `None` agreements bill every minute (after rounding); `Unlimited` agreements never produce an item.
7. **Amounts** are computed per item from the item's own minutes and its entry's snapshot rate, then rounded; there is no rounding of intermediate values and no per-period total in this fixture.
8. **Recall and re-approval.** Recall withdraws the period's billable items that are not invoiced (unapproved time is not unbilled work in progress) and keeps the rate snapshots, which are immutable once taken (M05 G). Re-approval reposts from scratch keyed by entry ID, so it never duplicates; entries that already have a snapshot keep its rate, entries without one get the rate current at that approval. Recall is refused once any of the period's items is invoiced; corrections then go through reversing entries (M13 rule 1), which this fixture does not cover.
9. **Balance input.** `balanceMinutesLeft` is the balance available to the case's entries before any of them is counted, so entries of the agreement outside the case are already reflected in it.

## Case index

| ID | What it proves |
| --- | --- |
| `covered-overage-nonbillable` | Guide 4.2 worked example: 60 minutes left; e1 is covered, e2 splits 30 into 15 covered and 15 overage; non-billable e3 posts nothing. |
| `fully-covered` | Both entries fit in the 120 minutes left: no billable item, a snapshot for each. |
| `exactly-exhausted` | 75 minutes of work against exactly 75 left: no zero-minute billable item is created. |
| `zero-balance-all-overage` | Nothing left: every billable minute is overage. |
| `negative-balance-counts-as-zero` | A balance already 30 minutes in overage counts as nothing left, never as extra minutes. |
| `single-entry-larger-than-balance` | One 135-minute entry against 60 left: 75 minutes overage. |
| `overage-in-start-order-not-input-order` | Entries listed out of order are counted in start order (c, b, a): c covered, b splits 30/10, a is all overage. |
| `same-start-ordered-by-entry-id` | Two entries starting at the same instant are counted in ordinal entry-ID order (e1 before e2), whatever the input order. |
| `dst-repeated-hour-ordered-by-instant` | On 1 November 2026, 01:30 EDT (05:30Z) is before 01:10 EST (06:10Z): order follows the instant, not the local clock. |
| `non-billable-charged-does-not-consume` | A non-billable entry charged to the agreement neither consumes the balance nor gets a snapshot. |
| `not-charged-bills-all` | Billable entries charged to no agreement are billed in full. |
| `work-order-entries-skipped` | Entries whose source is a work order are skipped entirely: no snapshot, no item, no balance used, even when billable and uncharged. |
| `work-order-only` | A period with only work-order time posts nothing. |
| `several-agreements` | Two Hours agreements, a time-and-materials agreement and uncharged time in one period: each balance is used on its own. |
| `rounding-15-per-entry` | Rounding to 15 applies per entry before counting: 50 -> 60 uses the balance, 20 -> 30 and 15 -> 15 are overage at their rounded minutes. |
| `rounding-6-per-entry` | Rounding to 6: 7 -> 12 and 13 -> 18 use the 30 minutes left; 1 -> 6 is overage. |
| `rounding-30-split` | Rounding to 30: 20 -> 30 is covered, 31 -> 60 splits 30 covered and 30 overage. |
| `rounding-only-for-agreement-time` | The agreement's rounding does not apply to time charged to no agreement: 7 minutes bill as 7. |
| `unlimited-never-overage` | An Unlimited entitlement covers everything: snapshots only. |
| `time-and-materials-agreement-rounded` | An agreement without an hours entitlement bills every minute, after its rounding (20 -> 30). |
| `amount-midpoint-away-from-zero` | 3 min at 150.10 = 7.505 and 1 min at 150.30 = 2.505 round away from zero to 7.51 and 2.51. |
| `amount-repeating-decimal` | 10 and 20 minutes at 125.00 are 20.8333... and 41.6666..., rounded per entry to 20.83 and 41.67. |
| `invalid-zero-minutes` | An entry of 0 minutes is refused. |
| `invalid-negative-minutes` | An entry of negative minutes is refused. |
| `invalid-rounding` | A rounding of 10 minutes (not 0, 6, 15 or 30) is refused. |
| `recall-reapprove-no-duplicates` | Approve, recall (items withdrawn, snapshots kept), approve again: exactly one item for e2, never two. |
| `recall-edit-reapprove-updates-item` | After recall e2 is corrected from 30 to 50 minutes; re-approval keys the item by entry: one item of 35 minutes. |
| `recall-edit-removes-overage` | After recall e2 is cut to 10 minutes; re-approval finds no overage, so no item remains. |
| `edit-while-approved-refused` | An approved period is locked: editing an entry is refused and nothing changes. |
| `recall-after-invoice-refused` | Once a posted item is on an invoice the period can no longer be recalled; items stay as they are. |
| `reapprove-keeps-snapshots-new-entry-new-rate` | Snapshots survive recall: e1 and e2 keep 150.00 while e4, added after recall, is rated at the re-approval's 160.00. |
| `repost-is-idempotent` | Running posting again for an approved period (a retry) changes nothing. |
| `approve-twice-refused` | A second approval of an approved period is refused; the items are unchanged. |
| `recall-when-open-refused` | Recalling a period that is not approved is refused. |
