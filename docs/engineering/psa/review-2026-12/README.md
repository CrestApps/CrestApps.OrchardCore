# PSA platform review (December 2026)

Status: first review, 24 December 2026. A second, independent review checks these findings before any work package starts; its result is added as chapter 4.

This is a review of the PSA plan (pull request #1378) and of its implementation (pull request #1558, branch `ma/psa-platform-implementation-6c7235` at `d4cbe9879`). It asks whether the plan matches the PSA products service providers use today, and whether the code is built from small reusable building blocks, reuses the blocks that exist, and is safe. It ends in a plan of work packages, each one a pull request against the same branch.

The earlier review of #1558 (16 December) looked for wrong results in billing, figures and data. Its findings are fixed and are not repeated here.

## Pages

| Page | What it holds |
| --- | --- |
| [1. Review of the plan](01-plan-review.md) | The plan against the industry: where it matches, where it is ahead and behind, the security baselines to update, the capabilities it lacks, and where it no longer describes the code (32 findings, P-01 to P-32) |
| [2. Review of the implementation](02-implementation-review.md) | What is built well, 46 reuse and structure findings by area (A to E), 16 that run across all the new code (X), and 20 security findings (S) |
| [3. Improvement plan](03-improvement-plan.md) | The rules every package follows (tests first, browser journeys, UI consistency), 31 work packages in 14 lanes and 4 waves, and 10 decisions for the maintainer |

## Verdict

**The plan** is industry-standard for the ticket-to-invoice spine and ahead on project scheduling, tested customer isolation and safe money paths. It is behind on supervised AI agents, on the capabilities providers buy next to a PSA (co-managed IT, licence reconciliation, documentation, business reviews) and on the finance of project-based services, because only products for managed service providers were studied. Two security baselines are out of date: two-factor sign-in is required of ten roles instead of every staff user, and the session limits cite a superseded revision of NIST SP 800-63B.

**The implementation** follows the repository's patterns on the inside: every block has its three layers, nothing references the PSA modules, records edit through display drivers, lists and forms use the shared patterns, and time, numbers, files and approvals go through their owners. Its weaknesses are at the edges of the blocks:

- A block carries what should plug into it: Resource Planning the Workforce sources, Rates the Staff card, RMM the ticket rules, Time Tracker the approval fields.
- Generic engines sit in the first module that needed them: an insight engine and single-owner KPIs in `Psa.Analytics`, a third recurrence runner, a fourth OAuth client, a third setup guide, a second customer home.
- Workflow activities, catalog views, record scope and the audit trail are written again in every module.

**Security:** no high-severity finding. Twenty medium and low ones, all in code this pull request adds. The patterns: a record trusts a posted id of another record (projects, expenses, requisitions); a record's page decides past a pending approval request (change orders, estimates, expenses, timesheets); a secret or token can be sent where an administrator points it (accounting refresh token, mailbox token, RMM webhook key); and service text is written unencoded into admin notices.

## What to fix first

| # | Finding | Package |
| --- | --- | --- |
| 1 | Service text written unencoded into admin notices (S-01) | WP-06, WP-07 |
| 2 | Pages that decide past a pending approval request (S-02) | WP-01, WP-02 |
| 3 | Posted account, agreement, project and ticket ids saved unchecked (S-08) | WP-01, WP-02, WP-06 |
| 4 | Accounting Sync can send any text secret to a configurable address (S-10) | WP-03 |
| 5 | Decision links that decide without sign-in for changes and articles (S-03) | WP-07 |
| 6 | The Gmail push endpoint and the mailbox token's destination (S-07, S-12) | WP-05 |
| 7 | Billing review bypassed through "Unbilled charges" (S-06) | WP-02 |
| 8 | Two-factor sign-in for every staff role (P-07) | WP-07 |
| 9 | Resource Planning and Projects that can't run without Workforce, Staff and Time Tracker (A-01, B-02) | WP-09, WP-10 |
| 10 | "Is this stage billable" decided four ways, and minutes rounded three ways (B-03, X-05) | WP-10 |

## How the review was done

The code was read at `d4cbe9879`; nothing was built or run. Seven passes read it by area, one compared the plan with the public documentation of the leading products and with the current standards, and each finding was read at the file and line it names. Findings marked ✔ in chapter 2 were opened a second time. Weaknesses that were found in code already on `main` are not listed here; they go to the maintainers privately.

Following `AGENTS.md`, no product is named. The product research is kept outside the repository.
