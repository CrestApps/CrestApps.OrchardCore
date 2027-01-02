# First verdicts on the open pull requests

2027-01-02, against `main` at [`c194aa8ea1`](https://github.com/CrestApps/CrestApps.OrchardCore/commit/c194aa8ea1). **All four are "not finished".** So far this is the part that needs no build: the state of each head, its inventory, and the conflicts. What two sites declare (02-P0-2), upgrades (02-P0-3) and proofs are still open, and no verdict here can become "ready" before them.

| Pull request | Head | Verdict | What stops it now |
| --- | --- | --- | --- |
| #1706 Orchard Core preview and jobs | `87ff84eaaf` | Not finished | 16 files conflict with `main`. Its author waits for a preview with OrchardCMS/OrchardCore#20578 |
| #1558 PSA platform | `f54352431c` | Not finished | 35 files conflict with `main` |
| #1321 Theme Designer | `a83c90c2ed` | **Not ready** | It doesn't compile: it needs Orchard Core packages that no preview has yet, as its description says. Changes were requested on 2026-12-31; the 15 findings are answered in a later commit and not reviewed again |
| #1781 Payroll taxes | `5f3a700db9` | Not finished | Nothing found yet. No conflict, and its Linux suites passed. Windows and browser suites haven't run on GitHub |

#1711 (Canadian direct deposit, `13825ea746`) has no conflict with `main`. Its full run was cancelled on 2026-12-27, so its Windows, browser and distributed suites have no result.

## What each one changes

From the merge base of each pull request to its head, by the inventory tool.

| | #1706 | #1558 | #1321 | #1781 |
| --- | --- | --- | --- | --- |
| New modules | 0 | 17 | 1 | 3 |
| Existing modules changed | 88 | 51 | 8 | 6 |
| Migration steps that only an existing site runs | 0 | 11 | 0 | 5 |
| Features, migration classes, recipe steps or permissions removed | None | None | None | None |
| New permissions in existing modules | None | 23, in Accounts, Approvals, DataConnectors, Inventory, Invoicing, KnowledgeBase, Tickets, TimeTracker and Users | None | None |
| New modules that no test on a site names | | AccountingSync.QuickBooksOnline, AccountingSync.Xero, Tickets.Assets | None | Geo.Census |

An upgrade rehearsal from `main` needs rows in these modules, because their new steps run nowhere else:

- #1558: Accounts (2 steps), Approvals (1), Assets (1), Inventory (2), Omnichannel.Managements (1), Tickets (3), TimeTracker (1).
- #1781: Payroll (5).

#1706 also edits five migration files. Only comments differ.

## Conflicts

Files that `git merge-tree` can't merge, for the heads above. Nothing was written to a branch.

| | `main` | #1706 | #1558 | #1321 | #1781 | #1711 |
| --- | --- | --- | --- | --- | --- | --- |
| #1706 | 16 | | 29 | 16 | 16 | Not tried |
| #1558 | 35 | 29 | | 33 | 37 | 1 |
| #1321 | 0 | 16 | 33 | | 0 | Not tried |
| #1781 | 0 | 16 | 37 | 0 | | 1 |

A pair's number holds the conflicts that each side already has with `main`, so #1321 and #1781 add almost none of their own.

**One conflict that git doesn't show.** #1706 has a test that refuses a background task without a stated reason. These tasks come from elsewhere and have to become jobs, or the combination fails:

- From `main`, added after #1706 last merged it: `PaidOrdersBackgroundTask`.
- From #1558 (10): `AccountingPrepaidUsageBackgroundTask`, `AccountingSyncBackgroundTask`, `AssetDiscoveryBackgroundTask`, `BillingPostingRulesBackgroundTask`, `EmailQuarantinePruningBackgroundTask`, `HeldTicketEmailBackgroundTask`, `PsaInsightBackgroundTask`, `PsaKpiSnapshotBackgroundTask`, `RecurringTicketsBackgroundTask`, `TimeApprovalPostingBackgroundTask`.
- From #1781 (2): `IncomeTaxRulesEndingBackgroundTask`, `PayrollTaxDueBackgroundTask`.

## Where the two new ones fit in the order

The plan's order is #1711 at any time, then #1706, then #1558. Recommended for the two it doesn't name:

- **#1781 before #1706.** It has no conflict and touches six existing modules. Its two background tasks then become jobs in #1706, together with the one from `main`.
- **#1321 after #1706.** Both move Orchard Core to a newer preview, and #1321 can't compile before that. #1706 should move to a preview that also has the packages #1321 needs.

## What was not checked

Nothing was built or run for this page, and none of the code in the pull requests was reviewed. The descriptions' own test results were not repeated. Open for each: what two running sites declare, an upgrade with data, ten proofs (#1706 and #1558: their upgrade rehearsals before they merge), and the combination of all of them.
