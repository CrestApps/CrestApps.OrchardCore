# First verdicts on the open pull requests

2027-01-02, against `main` at [`c194aa8ea1`](https://github.com/CrestApps/CrestApps.OrchardCore/commit/c194aa8ea1). **None is ready: two don't compile, and two are not finished.** So far this is the part that needs no build here: the state of each head, its inventory, and the conflicts. What two sites declare (02-P0-2), upgrades (02-P0-3) and proofs are still open, and no verdict here can become "ready" before them.

| Pull request | Head | Verdict | What stops it now |
| --- | --- | --- | --- |
| #1706 Orchard Core preview and jobs | `87ff84eaaf` | Not finished | 16 files conflict with `main`. Its author waits for a preview with OrchardCMS/OrchardCore#20578 |
| #1558 PSA platform | `ac8e544e43` | **Not ready** | It took in `main` on 2027-01-02, so it has no conflict any more, but that commit doesn't compile. CI reports CA1305 (a number turned into text without a culture) in `DefaultEstimateMarginService.cs`, and a missing `using System.Reflection` for `MethodInfo` in `IndexedReportDataSet.cs`. No .NET suite could run on it |
| #1321 Theme Designer | `a83c90c2ed` | **Not ready** | It doesn't compile: it needs Orchard Core packages that no preview has yet, as its description says. Changes were requested on 2026-12-31; the 15 findings are answered in a later commit and not reviewed again |
| #1781 Payroll taxes | `5f3a700db9` | Not finished | Nothing found yet. No conflict, and its Linux suites passed. Windows and browser suites haven't run on GitHub |

#1711 (Canadian direct deposit, `13825ea740`) has no conflict with `main`. Its [full run](https://github.com/CrestApps/CrestApps.OrchardCore/actions/runs/52071199894) passed on 2026-12-27: Windows, browser and distributed suites. A second run of the same commit was cancelled. `main` has moved since.

## What each one changes

From the merge base of each pull request to its head, by the inventory tool.

| | #1706 | #1558 | #1321 | #1781 |
| --- | --- | --- | --- | --- |
| New modules | 0 | 17 | 1 | 3 |
| Existing modules changed | 88 | 51 | 8 | 6 |
| Shared libraries changed | Abstractions, Core, Omnichannel.Automation.Core, SigningKeys.Core, YesSql.Core | Abstractions, Core, Omnichannel.Automation.Core, Parties.Abstractions, YesSql.Core | Abstractions, Core | Core |
| Migration steps that only an existing site runs | 0 | 11 | 0 | 5 |
| New migration classes in existing modules | 0 | 22 | 0 | 17 |
| Features, migration classes, recipe steps or permissions removed | None | None | None | None |
| New permissions in existing modules and libraries | None | 24, in Abstractions, Accounts, Approvals, DataConnectors, Inventory, Invoicing, KnowledgeBase, Tickets, TimeTracker and Users | None | None |
| New modules that no test on a site names | | AccountingSync.QuickBooksOnline, AccountingSync.Xero, Tickets.Assets | None | Geo.Census |

An upgrade rehearsal from `main` needs these modules on, with records in them. Their new steps run on no new site, and their new classes meet data that is already there:

- #1558, new steps: Accounts (2), Approvals (1), Assets (1), Inventory (2), Omnichannel.Managements (1), Tickets (3), TimeTracker (1).
- #1558, new classes: Approvals (1), Assets (4), ContactCenter (2), Inventory (4), Invoicing (1), KnowledgeBase (2), Omnichannel.Messaging.Email (1), Payroll (1), Resources (1), Teams (1), Tickets (4). Commerce registers one more that a shared library holds. The classes named `...FeatureDependenciesMigrations` turn on features that a module now needs, so they matter most on a site that had the module before.
- #1781: Payroll (5 steps, 8 classes), Taxation (9 classes).

#1706 also edits five migration files. Only comments differ.

## Conflicts

Files that `git merge-tree` can't merge, for the heads above. Nothing was written to a branch.

| | `main` | #1706 | #1558 | #1321 | #1781 | #1711 |
| --- | --- | --- | --- | --- | --- | --- |
| #1706 | 16 | | 31 | 16 | 16 | 0 |
| #1558 | 0 | 31 | | 2 | 4 | 1 |
| #1321 | 0 | 16 | 2 | | 0 | 0 |
| #1781 | 0 | 16 | 4 | 0 | | 1 |

Each pair was merged by itself, without `main` in between. #1706 has the same 16 files with #1321 and #1781 as with `main`, because both hold a `main` that is newer than the one #1706 knows. So #1321 and #1781 add none of their own there.

**One conflict that git doesn't show.** #1706 has a test that refuses a background task without a stated reason. These tasks come from elsewhere and have to become jobs, or the combination fails:

- From `main`, added after #1706 last merged it: `PaidOrdersBackgroundTask`.
- From #1558 (10): `AccountingPrepaidUsageBackgroundTask`, `AccountingSyncBackgroundTask`, `AssetDiscoveryBackgroundTask`, `BillingPostingRulesBackgroundTask`, `EmailQuarantinePruningBackgroundTask`, `HeldTicketEmailBackgroundTask`, `PsaInsightBackgroundTask`, `PsaKpiSnapshotBackgroundTask`, `RecurringTicketsBackgroundTask`, `TimeApprovalPostingBackgroundTask`.
- From #1781 (2): `IncomeTaxRulesEndingBackgroundTask`, `PayrollTaxDueBackgroundTask`.

## Where the two new ones fit in the order

The plan's order is #1711 at any time, then #1706, then #1558. Recommended for the two it doesn't name:

- **#1781 before #1706.** It has no conflict and touches six existing modules. Its two background tasks then become jobs in #1706, together with the one from `main`.
- **#1321 after #1706.** #1706 moves Orchard Core to a newer preview. #1321 doesn't, but it can't compile before somebody does. #1706 should move to a preview that also has the packages #1321 needs.

## What was not checked

Nothing was built or run for this page; what it says about compiling comes from GitHub's runs, and none of the code in the pull requests was reviewed. The descriptions' own test results were not repeated. Open for each: what two running sites declare, an upgrade with data, ten proofs (#1706 and #1558: their upgrade rehearsals before they merge), and the combination of all of them.
