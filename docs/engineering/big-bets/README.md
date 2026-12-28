# Implementation plans for eleven projects

Status: plans only (2026-12-28), reviewed once against the code (section 10). Nothing described under "Work" in these files is merged. The plans were checked against `main` at 159a3d2b and the open pull requests #1319 (5e474404), #1558 (22254a30), #1706 (92ba0cf9) and #1711 (13825ea7) at those commits.

The maintainer approved eleven projects and asked for a plan for each. This page is the index: the order, what depends on what, the work that several projects share, a checklist to track progress, and the decisions only the maintainer can make. Project 03 (releasing the unreleased modules to NuGet) is on hold, has no plan, and no plan here contains a release step.

## Contents

1. [The projects](#1-the-projects)
2. [Recommended order](#2-recommended-order)
3. [Dependencies](#3-dependencies)
4. [Shared work, built once](#4-shared-work-built-once)
5. [Status](#5-status)
6. [Decisions for the maintainer](#6-decisions-for-the-maintainer)
7. [What needs other people](#7-what-needs-other-people)
8. [How to work with these plans](#8-how-to-work-with-these-plans)
9. [What code alone cannot prove](#9-what-code-alone-cannot-prove)

## 1. The projects

| # | Plan | What it delivers | Items (S / M / L) | Useful first stop |
| --- | --- | --- | --- | --- |
| 01 | [Payroll tax for every state](01-payroll-tax-all-states.md) | Federal, state and local taxes on wages, unemployment, disability and leave, returns and files, Canada in depth, and a yearly routine; each figure compared with the official table | 77 (10 / 35 / 32) | Phase 0: a pay date in 2027 is right or is stopped, and the 2026 year-end forms are right |
| 02 | [Proof for every unreleased change](02-prove-every-unreleased-change.md) | A verdict on `main` since v2.1.5, #1319, #1706 and #1558: what differs, what is proven, and whether real sites upgrade, on three databases | 85 (20 / 47 / 18) | Phase 0: first verdicts on #1319 and #1558, and a suite that is green on any date |
| 04 | [An AI that does office work](04-ai-does-office-work.md) | A scored test of whole office jobs, five runs each, through the in-app assistant and MCP, then the fixes that raise the score | 48 (10 / 31 / 7) | Phase 0: the reference company and an honest first score |
| 05 | [Training business and Moodle mover](05-training-business-and-moodle-mover.md) | A branded training site that a visitor can buy and run, and a mover for a whole Moodle site with an account of everything not carried | 82 (15 / 54 / 13) | M1: a training business on its own server. Then M2: Moodle courses with their people and results |
| 06 | [Billing audit](06-billing-audit.md) | Compares what an IT services firm delivered, agreed and invoiced; each difference has evidence and a prepared correction. Starts after #1558 is merged | 59 (9 / 42 / 8) | Phases 1 to 3: a firm uploads its exports and gets findings, whatever tools it uses |
| 07 | [Call simulation and one calling-rules check](07-call-simulation-and-calling-rules.md) | One check, with stored evidence, for every outbound call and text; a simulator with a fake carrier, agents and customers whose failures can be replayed | 66 (9 / 49 / 8) | The check in front of every path (07, section 10 lists the items) |
| 08 | [Self-hosted speech](08-self-hosted-speech.md) | Open speech models on the operator's servers behind today's call runner, built only where measured numbers beat the hosted services | 38 (7 / 29 / 2) | Gate 0: what a call really costs. Failover (08-P3-1, 08-P3-2) also helps hosted speech |
| 09 | [Payment and permission attack tests](09-payment-and-permission-attack-tests.md) | Failures at every step of every payment, several servers, a separate judge of the money, and every kind of caller at every door | 63 (12 / 39 / 12) | Step 1 of its section 6 (5 items), then step 2: one-time checkout, end to end |
| 10 | [General ledger](10-general-ledger.md) | Double-entry books fed by the site's own invoices, payments, payroll and stock; statements, bank reconciliation and period close | 72 (7 / 48 / 17) | Phases 0 to 2: books by hand, statements, and invoices that post themselves |
| 11 | [Learning: the official tests](11-learning-official-conformance.md) | Scores from the official suites for xAPI, cmi5, SCORM, LTI, Open Badges and QTI, SCORM 2004 sequencing, and an honest accessibility report | 72 (18 / 46 / 8) | Phase 0: a published score for today's build |
| 12 | [Contact center scheduling](12-contact-center-scheduling.md) | Forecasts that are measured, staffing for agents with several skills by simulation, and schedules with the fewest paid hours for the same service | 65 (4 / 47 / 14) | 12-P0-2 to 12-P0-5: corrections that help every site that schedules from a forecast |

One item is one session and one reviewable pull request: S is up to about 500 changed lines, M about 1,500, L about 3,000, tests included. **727 items in all is a large programme, far more than one maintainer can review quickly**, and several items will likely split when built (the review expects about twice the listed pull requests for project 01), so the first stops matter more than the totals. Each is worth having if the project ends there.

## 2. Recommended order

**Now, in small pull requests that need nothing else**

1. **01 Phase 0: payroll after 31 December 2026.** Every shipped United States and Canada income tax rule ends on that day, so a later pay date gets no tax and no message. The United States case was run on 2026-12-28 (section 2.2 of the plan). The 2027 federal figures (01-P0-2) are written and tested and merge first, then 01-P0-1, which stops a run that has no current rule. The Canadian figures wait for official documents that could not be opened from the build environment.
2. **02-P0-1: an integration test on `main` that fails on some calendar days**, next on 31 December, and stops the merge queue with it, as it did on 2026-12-28. Its failure also skips the test suites that run after it. #1706 and #1558 each contain a different fix.
3. **12-P0-2 to 12-P0-5: forecast demand and the auto-scheduler use different interval lengths**, so part of the demand is lost on the way. This was run too (12, section 2). The correction makes some sites plan more hours, not fewer.
4. **05-P0-6: Moodle completion rules** are read from a path that real backups do not use, so their completion rules are lost.

**Next: make the open work safe to merge**

5. **02**: first verdicts on #1319 and #1558 (02-P0-2 to 02-P0-5), then upgrades and full verdicts. The cheapest set that would catch most release-breaking defects is: the date test, full CI on #1319, an upgrade from v2.1.5 with data, the existing suites on a second database, every feature on alone and together, a crawl of the admin pages for errors, and a list of declared differences. Almost every other project gets easier once these are merged. Recommended merge order: #1711 at any time, then #1319, #1706, #1558 (02, section 5.10).
6. The shared foundations of section 4, each inside the first project that needs it.

**Then, by track.** The tracks touch different modules, so they can run beside each other as far as review time allows.

| Track | Order | Why |
| --- | --- | --- |
| Payroll and books | 01 phases 1 to 4, then 10 phases 0 to 2, then a decision on the rest of 10 | State taxes are the largest gap in Payroll. The ledger can start with invoices and does not need them |
| Calls | 07 phases 0 to 2, then 07's simulator, then 08 and 12 | One gate for every call and text matters more than cheaper minutes or better schedules. 08's cost baseline (08-P0) and 12's phase 1 can start at any time |
| Payments and access | 09 phases 0 and 1 and the first money items, then the access matrix, module family by module family | It protects everything that takes money, and gives 07 and 12 the simulation kit |
| AI office work | 04 phase 0 (reference company and baseline), then its missing tools | The baseline must come before any tool is changed, and 02, 06 and 10 reuse the company |
| Learning | 11 phase 0 (baseline scores), 05 milestone M1 and then M2, then 11's standards beside 05's hosting | M1 and M2 are useful without hosting other people's sites, which is the larger commitment |
| Billing audit | 06, only after #1558 is merged | The maintainer's decision |

If only one track can run after the first two blocks, choose by who is waiting: 01 for employers, 07 for call centers, 09 for anyone taking payments.

## 3. Dependencies

"Needs" stops the work named; "better after" saves a rebase or a duplicate.

| Project | Needs | Better after | Gives to |
| --- | --- | --- | --- |
| 01 | Official documents; the hosts listed in its section 9 | #1319, #1558 for the employer editor | 04 (expected net pay), 10 (payroll liabilities), the pattern S5 |
| 02 | A private repository for sealed checks (S4) | | Everyone: S1, S4 and the verdicts |
| 04 | Model provider keys for scores; answers on the tools of #1487 | #1706 | 02, 06, 10: the reference company (S3) |
| 05 | #1319 for selling sites; a machine that can run Moodle for the mover | 02's database hosts, 09-P1 | 11 (course packages in real use) |
| 06 | **#1558 merged**, and for its later phases the stacked PSA pull requests it names | 04's reference company | 10 (mappings S7, S8) |
| 07 | Lawyers before automated telemarketing is on; 09-P1 for the simulator | #1319, #1706 | 08 (disclosure rules), 12 (simulated world) |
| 08 | Test calls and usage exports; later a GPU budget and speakers | #1319; 07's rules before real calls | 07 (measured machine-detection error rates) |
| 09 | The findings procedure (09-P0-1); S1's PostgreSQL option | #1319 for its access reader | 07 and 12: the simulation kit (S2) |
| 10 | An accountant for approved posting rules; #1558 for stock cost and expenses | #1319 | 01, 05, 06, 09: the only path to the books (S6) |
| 11 | Files behind hosts closed here; 1EdTech membership for certificates only | #1706 | 05 (record per lesson object, 11-P3-3) |
| 12 | A tenant's data for the final proof only | #1706, #1319 for some items; 09-P1 | |

## 4. Shared work, built once

The first project that needs a piece builds it as its owner's plan describes, and the others use it. Nobody builds a second one.

| # | Piece | Owner and items | Used by |
| --- | --- | --- | --- |
| S1 | Test sites on SQLite, PostgreSQL and SQL Server, and upgrade rehearsal from v2.1.5 | 02, phases 1 and 3. PostgreSQL in the test host is 02-P1-1; 09-P0-2 adds it if it comes first | All |
| S2 | Seeded simulation kit: virtual clock, scheduler, fault points, shrinking, replay file | 09, phase 1 (09-P1-1 to 09-P1-4). One clock type: the site clock of 04-P0-1 is its adapter | 04, 05, 07, 11, 12 |
| S3 | Reference company: deterministic people, orders, invoices, payroll, tickets and stock with answers worked out independently | 04, phase 0. The PSA layer starts from the fixtures of #1558 | 02, 06, 10 |
| S4 | Sealed checks: a private place, a runner that reports only scores, planted defects, and authors who do not build | 02, phase 2 | All |
| S5 | Dated legal rules: each value has a source, a first and a last day, and a rule that ended stops the work instead of counting as zero | A pattern, not a shared type. Taxation (01-P0-1) sets it first; 07 follows it in its own block | 01, 07 |
| S6 | Financial event feed: the only way money events reach the ledger | 10, 10-P0-2 and phase 2 | 01, 05, 06, 09 |
| S7 | Key and lookup for "this outside record is that record here" (source, kind, outside ID, record) | Whoever is first of 05-P5-6 and 06-P2-4. An import's result and a person's decision are two uses of one key and one lookup | 05, 06, 10 |
| S8 | Column profiles for uploaded files (which column is which field, date and number format, sign), in Content Transfer | 06-P2-7, or 10-P6-1 if it comes first | 06, 10 |
| S9 | Statistics for repeated runs and paired comparisons (intervals, sample sizes) in the test projects | Whoever is first of 04 and 08 | 04, 08, 12 |
| S10 | Handling of security findings: private report, fix, then a regression test with the fix | 09-P0-1, following [`SECURITY.md`](../../../SECURITY.md) | All |

New building blocks these plans propose: Site Limits, Site Backups and a Moodle module with its own core (05), Billing Audit (06), Outbound Rules (07), Speech Models (08), Financial Events, General Ledger and Payables (10). Each adds its row to [`building-blocks.md`](../building-blocks.md) in the pull request that creates it.

## 5. Status

Tick a phase here when its exit check passes; the items are ticked in the project's file by the pull request that delivers them.

### 01 [Payroll tax for every state](01-payroll-tax-all-states.md)

- [ ] **P0** Before the first 2027 pay date, and the 2026 year end (14 items)
- [ ] **P1** Sources, proof and status (6 items)
- [ ] **P2** Engine extensions (10 items)
- [ ] **P3** State income tax, in families (14 items)
- [ ] **P4** Unemployment, disability, leave (5 items)
- [ ] **P5** Local income taxes (6 items)
- [ ] **P6** Deposits, returns and files (United States) (12 items)
- [ ] **P7** Canada in depth (6 items)
- [ ] **P8** Keeping it current (4 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 02 [Proof for every unreleased change](02-prove-every-unreleased-change.md)

- [ ] **P0** First verdicts and true ground (12 items)
- [ ] **P1** Three databases (S1) (8 items)
- [ ] **P2** Sealed checks (S4) (8 items)
- [ ] **P3** Upgrade rehearsal (S1) (9 items)
- [ ] **P4** Comparison (11 items)
- [ ] **P5** `main` since v2.1.5 (18 items)
- [ ] **P6** Pull request #1319 (8 items)
- [ ] **P7** The other two, and all together (3 items)
- [ ] **P8** Pull request #1558 (5 items)
- [ ] **P9** Keep it (3 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 04 [An AI that does office work](04-ai-does-office-work.md)

- [ ] **P0** Company, harness and baseline (14 items)
- [ ] **P1** The full set, both lanes and CI (9 items)
- [ ] **P2** Missing tools (8 items)
- [ ] **P3** Right five times out of five (8 items)
- [ ] **P4** External clients that finish the job (4 items)
- [ ] **P5** Publish, shadow and pilot (5 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 05 [Training business and Moodle mover](05-training-business-and-moodle-mover.md)

- [ ] **P0** Baseline, decisions and proofs (6 items)
- [ ] **P1** Hosting building blocks (9 items)
- [ ] **P2** Running the business (10 items)
- [ ] **P3** Operating many sites (11 items)
- [ ] **P4** The training solution (12 items)
- [ ] **P5** Mover foundations (12 items)
- [ ] **P6** Carrying each kind of record (13 items)
- [ ] **P7** Proof and cut-over (6 items)
- [ ] **P8** Acceptance (3 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 06 [Billing audit](06-billing-audit.md)

- [ ] **P0** Re-check after the merge, decide, and set the sealed work going (5 items)
- [ ] **P1** The engine, pure and neutral (10 items)
- [ ] **P2** Module, evidence store, files and mappings (7 items)
- [ ] **P3** Findings and a firm that keeps its tools (7 items)
- [ ] **P4** The records CrestApps already has (8 items)
- [ ] **P5** Corrections (8 items)
- [ ] **P6** Connections instead of files (5 items)
- [ ] **P7** Switching with invoices that match (5 items)
- [ ] **P8** Proof at size, and one real firm (4 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 07 [Call simulation and one calling-rules check](07-call-simulation-and-calling-rules.md)

- [ ] **P0** Map, contracts and rule data (5 items)
- [ ] **P1** The gate (21 items)
- [ ] **P2** Every path through the gate (14 items)
- [ ] **P3** The simulator core (11 items)
- [ ] **P4** Real adapters, two nodes, whole site (7 items)
- [ ] **P5** Reality (5 items)
- [ ] **P6** Pacing under the cap (3 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 08 [Self-hosted speech](08-self-hosted-speech.md)

- [ ] **P0** Baseline: what a minute costs, how long callers wait, how good it is (10 items)
- [ ] **P1** Compare open options (6 items)
- [ ] **P2** Gateway and provider (9 items)
- [ ] **P3** Routing, limits and failover (5 items)
- [ ] **P4** Small models tuned for phone audio (4 items)
- [ ] **P5** Shadow, canary and rollout (4 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 09 [Payment and permission attack tests](09-payment-and-permission-attack-tests.md)

- [ ] **P0** Rules, proof of approach, money rules (3 items)
- [ ] **P1** Simulation kit (S2 core) (4 items)
- [ ] **P2** Test cluster (8 items)
- [ ] **P3** Fakes of the outside world (7 items)
- [ ] **P4** Money oracle (4 items)
- [ ] **P5** Money scenarios (14 items)
- [ ] **P6** Access matrix (18 items)
- [ ] **P7** Runs, score and upkeep (5 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 10 [General ledger](10-general-ledger.md)

- [ ] **P0** Policy and the event contract (7 items)
- [ ] **P1** Manual books and statements (11 items)
- [ ] **P2** Posting from invoicing and payments (10 items)
- [ ] **P3** Orders, stored value, processors and sales tax (9 items)
- [ ] **P4** Payroll, banking, expenses and other sources (6 items)
- [ ] **P5** Supplier bills and stock cost (7 items)
- [ ] **P6** Bank lines and reconciliation (8 items)
- [ ] **P7** Close (8 items)
- [ ] **P8** Scale and proof (6 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 11 [Learning: the official tests](11-learning-official-conformance.md)

- [ ] **P0** Baseline before any change (12 items)
- [ ] **P1** XAPI: clean on 1.0.3 and 2.0 (6 items)
- [ ] **P2** Cmi5: clean LMS test (7 items)
- [ ] **P3** SCORM: the ground for sequencing (8 items)
- [ ] **P4** SCORM: the sequencing behaviours (17 items)
- [ ] **P5** LTI Advantage platform (4 items)
- [ ] **P6** Open Badges 3.0 issuer (4 items)
- [ ] **P7** QTI import (6 items)
- [ ] **P8** Accessibility (6 items)
- [ ] **P9** Claims and upkeep (2 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

### 12 [Contact center scheduling](12-contact-center-scheduling.md)

- [ ] **P0** Corrected baseline, judge and data (13 items)
- [ ] **P1** Forecasting (12 items)
- [ ] **P2** Staffing several skills together (12 items)
- [ ] **P3** Shift optimization (14 items)
- [ ] **P4** The planner's work (6 items)
- [ ] **P5** During the day (4 items)
- [ ] **P6** Prove it in real use (4 items)
- [ ] Accepted: every criterion of section 4 is met or its exception is agreed

## 6. Decisions for the maintainer

Ordered by when they block work. Every plan has the full list in its section 11, with what happens if nobody answers.

| # | Decision | Recommendation | Blocks |
| --- | --- | --- | --- |
| 1 | 01: may an employer with a real reason continue when a tax rule is missing? | Yes, with a named, dated exception that a person records | Default is the recommendation |
| 2 | 01: who supplies the 2027 Canadian documents (T4127, TP-1015.F) and SSA's file specification, and may the build environment open the agencies' sites? | Open the sites listed in section 9; until then attach the files | Canadian pay dates in 2027 (01-P0-3), W-2 file codes, all states |
| 3 | 02: in which order do the open pull requests merge, and must each wait for its full verdict? | #1711 any time, #1319, #1706, #1558. #1319 and #1711 after a first verdict; #1706 and #1558 after their upgrade rehearsal | 06 entirely; parts of 05, 09, 10, 12 |
| 4 | 02: a private repository for sealed checks, closed to the sessions that build, and who writes the checks | One small private repository with one workflow started by hand | Every sealed score in every project |
| 5 | 09: may anyone besides the maintainer read security findings, and is private vulnerability reporting on? | Agents report privately; the maintainer opens the advisory | 09's first comparisons with real behavior |
| 6 | 07: may automated telemarketing run on rules no lawyer has reviewed, and which lawyers review them? | No, unless a named administrator confirms their own review | Turning it on by default, not the building |
| 7 | 04: may this project bring over the tools of closed #1487 that office work needs, under the new access rules? | Yes, about 50, following the maintainer's own review of that pull request | 04 phase 2; preparing payroll by AI |
| 8 | 04: may a tool that asks for approval be used through MCP when the person approves on the site? | Yes, off by default, never for security tools | 04 phase 4 |
| 9 | 04 and 08: spending limits and keys for model providers, test calls, and later GPUs | Set the limit after the first small run shows what one run uses | Scores (04), gate 0 and later (08) |
| 10 | 05: may sites still be sold from the Default tenant, and who operates paying customers' sites? | Sell from a parent tenant only. Decide on operating before phase 3; until then offer the self-hosted recipe and the mover | 05 phase 3 and live sales |
| 11 | 06: may the neutral file formats and sealed firms start before #1558 merges? | They could, but nothing starts unless the maintainer says so | Nothing; the default follows the maintainer's "after" |
| 12 | 06: may the names of outside products appear in public connectors? | Decide per product, starting with the pilot firm's | 06-P6-4 |
| 13 | 10: go on after phase 2, and who is the accountant? | Stop after phase 2, ask users, then decide. Name the accountant now | 10 phases 3 to 7; approved posting rules |
| 14 | 10: does the optional ledger stand beside the decision in #1558 that the general ledger stays in outside accounting software? | Yes: a site chooses, and nothing changes for a site that keeps outside software | 10-P0-4 |
| 15 | 08: is a 30% saving at the real call volume enough, and do open models hosted by a third party count? | Yes to both; report the result against 80% | Gates 0 and 1 |
| 16 | 11: 1EdTech membership, and for which certificates? | Decide when the public checks are green; LTI first | Certificates only |
| 17 | 12: is the corrected system the right comparison for 5% fewer paid hours? | Yes, with today's system shown beside it, because the corrections alone change the hours. For agents with several skills, run both comparison set-ups and take the better (12, question 12) | Every claim of project 12 |
| 18 | 01: ship the states that today's method already fits (Michigan, Virginia, Massachusetts) before the rest of the groundwork? | Yes, right after 01-P1-2 and 01-P2-1; in the plan's order the first state tax is a long way off | When employers see any state tax |
| 19 | 02: start with the cheap set in section 2 and defer sealed planted defects, screenshot comparison and the changelog ledger? | Yes | How soon the open pull requests can merge |
| 20 | 07: turn on opt-out and do-not-call enforcement before consent records (split 07-P1-6)? And how are existing consents imported, since automated telemarketing is refused without them? | Split it; plan the import before 07-P2-13 | The first enforcement; live campaigns |
| 21 | 04: may an AI tool lock timesheets? Today locking a pay period stays on admin pages | Decide before 04 phase 2 | One item of 04 |
| 22 | 06: a guided upload with its own column profiles, or destination steps for Orchard's data pipelines (06, question 12)? | Pipelines, unless billing staff must upload without an administrator's setup | 06 phase 2 |

## 7. What needs other people

| Who | For | Projects |
| --- | --- | --- |
| Payroll professional | Reading the 2027 figures before the first live pay; the level "Reviewed" per state | 01 |
| Accountant | Signing the default postings, one month in parallel | 10 |
| Telemarketing and messaging lawyers, United States and Canada | Rule sheets, disclosure, retention | 07, 08 |
| Lawyer for terms, privacy, recordings, employment | Hosting customers, voice recordings, schedule notice laws, a firm's data agreement | 05, 06, 08, 12 |
| Authors and keepers of sealed checks who build nothing in that project | Every sealed score | All |
| Real users with permission to use their data | An office (04), a Moodle site (05), an IT services firm (06), a contact center (12), a closed month (10) | 04, 05, 06, 10, 12 |
| Accessibility tester and a daily screen reader user | The accessibility report | 11 |
| Account owners | Model providers, Stripe and Plaid test accounts, a carrier test account, a GPU account, 1EdTech, tax agency enrolments, mail and DNS for hosting | 01, 04, 05, 07, 08, 09, 10, 11 |

## 8. How to work with these plans

- **One item, one pull request.** The pull request names the item (`01-P0-1`), meets its checks, and ticks its box in the plan. If building shows that the plan is wrong, correct the plan in the same pull request and say why.
- **Check before you start.** The plans describe `main` on one day. Open the files an item names first; if the code has moved, update section 2 of the plan.
- **Repository rules apply to every item** and are not repeated: [`AGENTS.md`](../../../AGENTS.md), [`CLAUDE.md`](../../../CLAUDE.md) and [`building-blocks.md`](../building-blocks.md), including browser journeys, UX checklists, recipes and documentation.
- **Builders do not see sealed checks**, and whoever writes them does not build that project. A score is reported, never the cases (S4).
- **This repository is public.** A suspected security problem never goes into an issue, a plan, a commit message or a public CI log (S10).
- **Background work:** if #1706 is merged, write new recurring work as Orchard Core jobs; the plans name the affected items.

## 9. What code alone cannot prove

- **Tax:** matching an agency's tables is evidence, not a guarantee. Filing needs enrolment, and whoever files is responsible.
- **Calling law:** the rules are data a lawyer must review. The simulator shows that the software follows its rules, not that the rules are the law.
- **Books:** balanced entries can still be in the wrong account. Only an accountant can approve the postings.
- **Certification:** passing a public test suite is not a certificate. The certificates belong to the organizations that issue them.
- **Savings and gains:** cheaper AI minutes (08), fewer paid hours (12) and money found by an audit (06) are targets. Each plan says how it is measured and when to stop if it is not reached.
- **Real use:** made-up companies find defects. They do not show that the result works for a real office, school, firm or contact center.

## 10. The review, and what it did not check

A second pass challenged each plan against the code on 2026-12-28 and corrected the plans in place. The main corrections:

- 01: a missing tax rule was found by jurisdiction, not by tax code, so one hand-entered rule could hide a missing one. Added items and gaps for backup withholding's payment threshold and for people with no home or work place.
- 02: the date test's failure is confirmed. Sealed checks no longer block merging #1706 and #1558. Resolving the four pull requests in order touches about 47 files.
- 05: Orchard Core's Tenants and Feature Profiles features run only in the Default tenant, so selling from a parent tenant was redesigned.
- 10: several posting rules were wrong, among them cash in transit that never cleared and gift cards and donations booked as revenue.
- 07, 08, 09, 11 and 12: missing existing guards, checks that could not run, and acceptance criteria that could pass while the goal failed.

Still unverified, so check these when the item that needs them is built:

- 01: state sources were not opened, and the state families and reciprocity pairs were checked by count only.
- 07: every legal value comes from search summaries. Canadian and Washington calling hours are unconfirmed.
- 08: two model licences are unresolved.
- 11: 1EdTech's certification guides and the ADL pages were not opened.
- 04: the facts about the MCP specification come from search summaries.
- 06 and 10: no accounting standard or bank format was checked against its source.

