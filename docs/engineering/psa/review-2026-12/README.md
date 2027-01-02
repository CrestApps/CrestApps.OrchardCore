# PSA platform review (December 2026)

Status: reviewed twice, 24 December 2026. A second, independent review checked every finding and the plan before any work package starts. Chapter 4 records it, and chapters 1 to 3 are corrected to the result both reviews agree on.

This is a review of the PSA plan (pull request #1378) and of its implementation (pull request #1558, branch `ma/professional-services-platform-implementation-6c7235` at `d4cbe9879`). It asks whether the plan matches the PSA products service providers use today, and whether the code is built from small reusable building blocks, reuses the blocks that exist, and is safe. It ends in a plan of work packages, each one a pull request against the same branch.

The earlier review of #1558 (16 December) looked for wrong results in billing, figures and data. Its findings are fixed and are not repeated here.

## Pages

| Page | What it holds |
| --- | --- |
| [1. Review of the plan](01-plan-review.md) | The plan against the industry: where it matches, where it is ahead and behind, the security baselines to update, the capabilities it lacks, and where it no longer describes the code (32 findings, P-01 to P-32; one withdrawn) |
| [2. Review of the implementation](02-implementation-review.md) | What is built well, 46 reuse and structure findings by area (A to E), 16 that run across all the new code (X), and 20 security findings (S) |
| [3. Improvement plan](03-improvement-plan.md) | The rules every package follows (tests first, browser journeys, UI consistency), 59 work packages in four steps, and 20 decisions for the maintainer |
| [4. Second review](04-second-review.md) | What the second review confirmed (64 findings), corrected (49) and refuted (1), the 31 findings it added, and the corrections to the plan |

## Verdict

**The plan** is industry-standard for the ticket-to-invoice spine and ahead on project scheduling, tested customer isolation and safe money paths. It is behind on supervised AI agents, on the capabilities providers buy next to a PSA (co-managed IT, licence reconciliation, documentation, business reviews) and on the finance of project-based services, because only products for managed service providers were studied. Two security baselines are below current guidance: two-factor sign-in is required of ten roles instead of every staff user, and the password rules are below NIST SP 800-63B-4. The session limits are stricter than that standard.

**The implementation** follows the repository's patterns on the inside: every block has its three layers, nothing references the PSA modules, records edit through display drivers, lists and forms use the shared patterns, and time, numbers, files and approvals go through their owners. Its weaknesses are at the edges of the blocks:

- A block carries what should plug into it: Resource Planning the Workforce sources, Rates the Staff card, RMM the ticket rules, Time Tracker the approval fields.
- Generic engines sit in the first module that needed them: an insight engine and single-owner KPIs in `ProfessionalServices.Analytics`, a third recurrence runner, a fourth OAuth client, a fourth setup guide, a second customer home.
- Workflow activities, catalog views, record scope and the audit trail are written again in every module.

**Security:** no high-severity finding. Nineteen medium and low ones from the first review (a twentieth, S-20, turned out to be a design point) and six medium ones from the second, all in code this pull request adds. The patterns: a record trusts a posted id of another record (projects, expenses, requisitions); a record's page decides past a pending approval request (change orders, estimates, expenses, timesheets); a secret or token can be sent where an administrator points it (accounting refresh token, mailbox token, RMM webhook key); and service text is written unencoded into admin notices. The second review added: a withdrawn request reopens the page decision, a customer can approve a change order before the provider has, asset discovery can move another customer's asset, and a decision under a lock can overwrite another.

**Wrong results**, found by the second review: project margin leaves out labor logged on tasks, first contact resolution counts the wrong tickets, time accepted from an AI suggestion is not linked like logged time, and one monitoring alert can open two tickets.

## What to fix first

| # | Finding | Package |
| --- | --- | --- |
| 1 | Decisions made past a pending approval request, by a page, the portal or a withdrawn request (S-02, SN-1, SN-2) | WP-01, WP-02a, WP-02b, WP-31 |
| 2 | Posted account, agreement, project and ticket ids saved unchecked (S-08) | WP-01, WP-02b, WP-06 |
| 3 | Service text written unencoded into admin notices (S-01) | WP-06 |
| 4 | Accounting Sync can send any text secret to a configurable address (S-10) | WP-03 |
| 5 | Decision links that decide without sign-in (S-03, SN-4) | WP-07a |
| 6 | The Gmail push endpoint and the mailbox token's destination (S-07, S-12) | WP-05a, WP-05b |
| 7 | Billing review bypassed through "Unbilled charges"; a posting rule limit that ignores currency (S-06, ABN-2) | WP-02a |
| 8 | An asset moved to another customer by serial number; a decision under a lock that overwrites another (SN-3, ABN-1) | WP-34, WP-02b, WP-31 |
| 9 | Wrong KPI figures and unlinked AI time (EXN-1 to EXN-8) | WP-35, WP-36 |
| 10 | Resource Planning and Projects that can't run without Workforce and Rates (A-01, B-02) | WP-09a, WP-10b |

Two-factor sign-in for every staff role (P-07) and the password rules (PN-1) change an approved decision and wait for the maintainer (OD-12).

## How the review was done

The code was read at `d4cbe9879`; nothing was built or run. Seven passes read it by area, one compared the plan with the public documentation of the leading products and with the current standards, and each finding was read at the file and line it names. Findings marked ✔ in chapter 2 were opened a second time. A second review on a different model then tried to refute each finding and audited the plan; the first reviewer re-opened the code for every correction that changes a fix, a severity or a package (chapter 4). Weaknesses that were found in code already on `main` are not listed here; they go to the maintainers privately.

Following `AGENTS.md`, no product is named. The product research is kept outside the repository.
