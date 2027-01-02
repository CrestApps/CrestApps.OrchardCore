# 02. Prove that every unreleased change works

Status: started (2027-01-02). Built: 02-P0-1, 02-P0-10 and 02-P0-11; results are in [`docs/engineering/verification`](../verification/README.md). The rest was checked against `main` at 159a3d2b, and against the open pull requests #1319 (5e474404), #1558 (22254a30), #1706 (6479b172) and #1711 (13825ea7) at their heads late on that date. Progress is tracked in [#1734](https://github.com/CrestApps/CrestApps.OrchardCore/issues/1734).

This plan gives the maintainer an answer, with evidence, to one question: does everything that changed since release v2.1.5 work, and does each large open pull request change only what it means to change? It covers `main` since v2.1.5, #1319 and #1558, on SQLite, PostgreSQL and SQL Server, with upgrades from real v2.1.5 sites. Maintainer's decision: Claude tests all of the changes to ensure everything works correctly. It also builds two pieces that the other projects use: test sites on three databases with an upgrade rehearsal (S1), and a private place for checks that builders cannot see (S4).

## Contents

1. [Outcome and limits](#1-outcome-and-limits)
2. [What exists today](#2-what-exists-today)
3. [Gaps](#3-gaps)
4. [Definition of complete](#4-definition-of-complete)
5. [Design and where the code goes](#5-design-and-where-the-code-goes)
6. [Work](#6-work)
7. [Tests](#7-tests)
8. [Risks and the hardest part](#8-risks-and-the-hardest-part)
9. [What needs a person](#9-what-needs-a-person)
10. [Dependencies and shared work](#10-dependencies-and-shared-work)
11. [Open questions](#11-open-questions)
12. [Assumptions and what was not verified](#12-assumptions-and-what-was-not-verified)
13. [Appendix: which modules a site test names](#13-appendix-which-modules-a-site-test-names)

## 1. Outcome and limits

### 1.1 What it is

- **A first verdict early.** With small tools and one database, #1319, #1558 and their combination get a page that says what was found and what is still open (P0). Everything after that makes the answer stronger.
- **A one-page verdict** for `main`, for #1319, for #1558 and for the four open pull requests together: ready, ready with listed changes in behaviour, not ready, or not finished. Each names the exact commits it is about.
- **A comparison tool** that runs the same scenarios on the base and on the branch and lists what differs (5.4.1). Every difference is sorted into intended or not intended.
- **Upgrade rehearsals** from a site that v2.1.5 made and filled, to `main` and to each pull request, on three databases.
- **A module check** that every module passes: on, off, in different orders, pages, settings, export and import. **A proof for each item in #1319's own list**: a test that fails without the change and passes with it.
- **A measured detection rate**: defects planted by someone else, and how many of them this whole system finds.

### 1.2 What it is not

- Not a release. Nothing here packs, tags or publishes a package.
- Not the repair of everything it finds. Small test repairs are here. A defect in a module goes to that module's owner or to the pull request that made it.
- Not attack testing of payments and permissions. Project 09 does that; this project lists differences in permissions between two versions and runs 09's suites on both.
- Not a rewrite of the existing suites. They stay, and the comparison runs beside them.
- Not live calls, real banks, real card networks or real carriers. The verdict page names what only a live check can show.
- Not an upgrade path from preview packages. The migration guard already states that boundary ([`MigrationAdditiveOnlyGuardTests`](../../../tests/CrestApps.OrchardCore.Tests/Architecture/MigrationAdditiveOnlyGuardTests.cs)). Moving a site from today's `main` to a branch is rehearsed all the same, because the new upgrade steps of the pull requests run only there.

### 1.3 Words used here

A **side** is one version of the code, running as its own process: v2.1.5, `main`, a pull request, or several merged. A **surface** is one thing that can be compared, such as the list of features or an HTML page. A **difference** is a place where two sides disagree after ids, times and other noise are taken out. It is **intended** when the pull request says it makes it, or it follows from something it says. An **oracle** is how a check knows the right answer. A **planted defect** is a small fault put into a copy of the code on purpose, to see whether the checks find it.

## 2. What exists today

Verified by reading the files, by `gh api` calls for pull requests, comparisons and CI runs, and by a shallow clone of tag v2.1.5. Counts are from scripts run on 2026-12-28 and repeated with a second script; work item 02-P0-10 makes them a repeatable tool.

### 2.1 How big the unreleased change is

| Measure | v2.1.5 | `main` at 159a3d2b | Added by #1319 | Added by #1558 |
| --- | --- | --- | --- | --- |
| Commits | release of 2026-09-21 on branch `release/2.1` | 849 commits that v2.1.5 does not have | 698 | 330 |
| Changed files | | | 2,104 (+130,889, −7,816) | 3,048 (+252,472, −4,934) |
| Modules | 50 | 172, plus one theme | none | 17 |
| Features declared in manifests | 75 | 366 | 2 | 37 |
| Projects under `src` | 75 | 364 | | |
| C# files in `Migrations` folders | 55 | 366 | 16 changed | 38 new, 8 changed |
| .NET, Orchard Core | .NET 10, Orchard Core 3.0 | .NET 11, Orchard Core 4.0.0-preview-19273 | same | same |
| YesSql, CrestApps.Core | 5.4.7, 1.2.1 | 6.3.0, 2.0.0-preview.430 | same | same |

- **123 modules are new since v2.1.5 and one is gone** (`CrestApps.OrchardCore.DialPad`; the [3.0.0 changelog](../../../src/CrestApps.Docs/docs/changelog/3.0.0.md) says so). Nothing of the new ones ever ran on a released site, so there is no old behaviour to compare with.
- **The other 49 modules all changed.** 24 of the 55 migration files of v2.1.5 changed, and 39 migration files were added to modules that v2.1.5 already had: in AI (12), Omnichannel.Managements (10), Reports (6), Telephony (4), AI.Chat.Interactions (2), and one each in AI.Chat, AI.Mcp, ContentAccessControl, ContentFields and Users.
- **v2.1.5 is not an ancestor of `main`.** It sits on `release/2.1`, which left `main` at v2.0.0 and has 23 commits of its own, most of them backports. Nobody has listed whether each is on `main` in some form.
- The changelog of 3.0.0 has about 1,340 bullets: 299 under "New Modules", 362 under "Breaking Changes" and 677 under "Change Logs". It is the best written list of what is meant to be different.
- v2.1.5 is on nuget.org (`CrestApps.OrchardCore.Cms.Core.Targets` 2.1.5 and the packages it brings), so an old site can be made from real packages.

### 2.2 The open pull requests

| Pull request | State on 2026-12-28 | Compared with `main` | Suites that ran on its head |
| --- | --- | --- | --- |
| #1319 November 2026 review | Open, mergeable, moving | 698 ahead, 0 behind | Linux build, unit, activation, integration and JavaScript suites passed. Windows, browser and distributed suites were skipped: it has no `full-ci` label |
| #1558 PSA platform | Open, mergeable, moving; other pull requests merge into it | 330 ahead, 0 behind | All suites passed on both systems, on 28 December. Its SQL Server job was skipped, because it runs only after a push to `main` |
| #1706 Orchard Core preview 19276, background work as jobs | Open, moving; another pull request is stacked on it | 8 ahead, 1 behind | Linux suites passed; in the full run the Windows integration job was still running when checked |
| #1711 Canadian direct deposit files | Open | 1 ahead, 0 behind | Not checked in detail |

A trial merge (`git merge-tree`, nothing written to the repository) shows the textual conflicts:

| Pair | Files both change | Conflicts | Where |
| --- | --- | --- | --- |
| #1319 and #1558 | 80 | 13 | Mostly `Startup.cs` of Accounts, Agreements, Commerce and Users; the invoice, estimate and inventory admin controllers; `package.json`; one ticket view deleted on one side and changed on the other |
| #1319 and #1706 | 96 | 24 | Mostly `Startup.cs` and manifests where background tasks became jobs; Subscriptions and ContentTransfer jobs and their tests |
| #1558 and #1706 | 49 | 12 | Startups, the ContactCenter manifest, documentation, one public API baseline, and the same test repaired in two ways |
| #1711 with #1319 or #1558 | 6 each | 0 | |

Text conflicts are the small part. Two rule conflicts can be predicted from the code: #1706 brings an architecture test that refuses a background task without a stated reason, while #1558 adds ten; and #1319 brings shrink-only allowlists (file and method size, one type per file, and others) that have never seen the code of #1558. #1319 adds one too (`GeneratedImageRetentionBackgroundTask`). Either pull request can pass alone and the pair fail.

Merged one after another in the order of 5.10, the trial gives no conflict for #1711 and #1319, then 24 files when #1706 is added and 23 when #1558 is added. The other orders tried (#1706 before #1319, #1558 before #1706, #1558 first) also give 47 in all. The order changes who resolves them, not how many there are.

### 2.3 Test projects and what they can do

| Area | What it does today | Where |
| --- | --- | --- |
| Unit suite | About 22,000 test methods; 34,188 test cases on `main`. Runs in several processes at once, one test at a time inside each, and fails if a declared test did not run | [`CrestApps.OrchardCore.Tests`](../../../tests/CrestApps.OrchardCore.Tests/README.md), [`run-unit-tests.ps1`](../../../tests/run-unit-tests.ps1) |
| Site host | `OrchardTestHost`: a real host on a loopback port, tenants from a setup recipe, features, recipes from JSON, users, a signed-in client. **SQLite, or SQL Server when `CRESTAPPS_TEST_SQLSERVER_CONNECTION` is set. No PostgreSQL.** Always a new temporary folder that is deleted at the end, so it cannot start on an existing site. It turns off Orchard Core's document concurrency check and SQLite connection pooling, which real sites have on | [`OrchardTestHost.cs`](../../../tests/CrestApps.OrchardCore.Testing/OrchardTestHost.cs), [`TestDatabase.cs`](../../../tests/CrestApps.OrchardCore.Testing/TestDatabase.cs) |
| Integration suites | Nine projects with 684 test methods: Agreements, Banking, Commerce, FollowUps, Learning, PaymentAuthorizations, Signatures, Surveys, TenantHierarchy | [`tests/`](../../../tests) |
| Activation suite | Contact Center and neighbouring features, each on its own tenant | [`ContactCenter.FeatureActivationTests`](../../../tests/CrestApps.OrchardCore.ContactCenter.FeatureActivationTests/ContactCenterFeatureActivationHost.cs) |
| Distributed suite | Several nodes on one Redis; two migration tests and two query plan tests on PostgreSQL, at the level of a store, not of a site | [`ContactCenter.DistributedTests`](../../../tests/CrestApps.OrchardCore.ContactCenter.DistributedTests/Migrations/CallSessionPostgresMigrationTests.cs) |
| Browser suites | 53 site journeys and 171 soft phone tests, desktop and phone width, with accessibility and UX checks and screenshots kept as an artifact. Screenshots are not compared with anything | [`PlaywrightTests`](../../../tests/CrestApps.OrchardCore.PlaywrightTests/Infrastructure/SiteFixture.cs), [`Testing.Playwright`](../../../tests/CrestApps.OrchardCore.Testing.Playwright/SitePage.cs) |
| Public API | 20 approved baselines, all of Accounts, Contact Center, Omnichannel and Telephony (25 on #1319), out of 364 projects | [`PublicApiApprovalTests.cs`](../../../tests/CrestApps.OrchardCore.Tests/PublicApi/PublicApiApprovalTests.cs) |
| Migrations | A guard that migrations only add; a runner that walks an upgrade chain; a SQLite table snapshot that compares a new table with an upgraded one; seven test files that use them | [`MigrationChainRunner.cs`](../../../tests/CrestApps.OrchardCore.Tests/Migrations/MigrationChainRunner.cs), [`SqliteSchemaSnapshot.cs`](../../../tests/CrestApps.OrchardCore.Tests/Migrations/SqliteSchemaSnapshot.cs) |
| Upgrade of a whole site | One suite imitates an older release by dropping tables and setting a migration version back. No test starts from a site that an old version made | [`AgreementMigrationTests.cs`](../../../tests/CrestApps.OrchardCore.Agreements.IntegrationTests/AgreementMigrationTests.cs) |
| Outbound calls | A recorder of every HTTP request a test makes, used by one suite | [`HttpEgressRecorder.cs`](../../../tests/CrestApps.OrchardCore.ContactCenter.FeatureActivationTests/HttpEgressRecorder.cs) |
| Golden answers | Checksummed fixtures written by somebody other than the builder. #1558 extends them to billing, projects, rates, planning and time | [`tests/fixtures/psa`](../../../tests/fixtures/psa/agreements), and `tests/fixtures/psa/README.md` in #1558 |

### 2.4 What CI runs

- **On every push to a pull request** ([`pr_ci.yml`](../../../.github/workflows/pr_ci.yml)): Linux only; build with warnings as errors, unit, activation, integration and JavaScript suites.
- **In the merge queue, on `main`, on approval or with the `full-ci` label** ([`full_ci.yml`](../../../.github/workflows/full_ci.yml), [`main_ci.yml`](../../../.github/workflows/main_ci.yml)): the same on Linux and Windows, plus the browser and distributed suites. All of them share [`build_and_test.yml`](../../../.github/workflows/build_and_test.yml).
- **The unit suite no longer runs as one serial process.** It runs one process per core (at most 8), and Windows splits it over three jobs. Inside one process the tests still run one at a time.
- **The other integration suites run one after another in one job, and the first failure skips the rest.** While the test of 2.5 fails, the Signatures, Payment Authorizations and Follow-ups suites do not run.
- **The merge queue gives a required check 60 minutes** (the ruleset of `main`). The full run of #1558 took 67, so as it is it would time out in the queue.
- **No workflow on `main` starts SQL Server.** #1558 adds one SQL Server job for its own suite, after pushes only. The PostgreSQL and SQL Server provisioning tests of Tenant Hierarchy skip in CI because their variables are not set. Some Surveys tests use SQL Server LocalDB where the machine has it.
- **Measured size of a full run:** the run on `main` of 2026-12-25 used 228 runner-minutes over 14 jobs and took 41 minutes from start to end. The run of #1558 on 2026-12-28 took 67 minutes, with the Windows integration job the longest.
- **A flaky browser test is not retried.** A failed build is retried once, because of a known fault of the Razor generator on Windows.

### 2.5 Tests that depend on the date

Two unit tests with fixed November dates used to fail as those dates aged. At this commit they no longer do, and a different test does:

| Test | What was found |
| --- | --- |
| [`TicketPortalTests`](../../../tests/CrestApps.OrchardCore.Tests/Tickets/TicketPortalTests.cs), the guest link | Does not depend on the date. The test moves its own clock, and `SignedTokenService` reads that clock since #1507 (2026-12-14). Before that it also asked the machine's clock |
| [`InvoiceDeliveryTests`](../../../tests/CrestApps.OrchardCore.Tests/Invoicing/InvoiceDeliveryTests.cs), the share link | Repaired by #1509 (2026-12-14). It uses the real time and passes on any date; its comment still describes the old service |
| [`AgreementBillingTests`](../../../tests/CrestApps.OrchardCore.Agreements.IntegrationTests/AgreementBillingTests.cs), `AnAgreementThatEndedDaysAgo_IsRenewedByTheHourlyTask_AndTheRenewalIsCharged` | **Fails on some days, on `main` too.** On 2026-12-28 it failed the merge queue run of #1726 on Linux and Windows, and at least seven pull request runs on five branches. The renewal starts two days before today and is charged for the days left in that month: 6 of 31 days at 300 is 58.06, and the test payment provider treats amounts ending in .02, .03 and .05 to .09 specially (.06 stays in process; on 31 December the amount is 29.03). By that arithmetic it meets a special amount on 58 of the 1,461 days of 2026 to 2029: the 28th and the 31st of every month with 31 days, and 26 and 29 February 2028 |

So `main` was green on 25 December and the same code is red on the 28th. #1706 (a whole amount per day) and #1558 (a fixed price of 251,720) each repair that test, and the two repairs conflict. Calculated for the same 1,461 days, neither comes to a special amount.

**The unit suite has no failure 90 days ahead.** The Release build of `main` was run twice on Linux on 2026-12-28, each time as one process of about 20 minutes:

| Date the tests saw | Run | Passed | Failed | Skipped |
| --- | --- | --- | --- | --- |
| 2026-12-28 | 34,188 | 34,171 | 0 | 17 |
| 2027-03-28 (`libfaketime` 0.9.12, `+90d`) | 34,188 | 34,170 | 1, not caused by the date | 17, the same ones |

The one is `LayeringRatchetTests.EveryModuleAssembly_IsBuiltForTheScan`. It takes the build configuration from the name of the folder the tests run in, and this run used a copy in a folder with another name; it fails there without the moved clock too. The skipped tests need SQL Server LocalDB (15), a real Asterisk, or a font. So the date risk that is left sits in the integration, activation and browser suites, which were not run on another date, and in dates such as month ends that 90 days ahead does not show.

The search for similar tests found:

- 198 test files read the real clock (`DateTime.UtcNow`, `Now`, `Today`, `DateTimeOffset.UtcNow` or `TimeProvider.System`): 139 in the unit suite, 59 in the site suites. #1319 raises it to 233 and #1558 to 214. About 50 of them also hold a fixed date of this century.
- Nine files do calendar arithmetic on the real clock, the pattern of the failing test: six integration tests of agreements, invoices and late payments, two Learning suites and `PayProfileTests`.
- No C# file under `src` reads `DateTime.UtcNow`, `Now` or `Today` (13 lines use `TimeProvider.System`); a [ratchet](../../../tests/CrestApps.OrchardCore.Tests/Architecture/DuplicatePatternRatchetTests.cs) keeps it so. Eight classes use the framework's time-limited data protector, which asks the machine's clock.
- A search cannot prove that the rest are safe. Running them on other dates can.

**Moving the clock works.** Under `libfaketime` with an offset of 90 days a small .NET 11 program saw the new date, and a token of the framework's time-limited protector had expired. Versions 0.9.8 and 0.9.12 kept delays correct with default settings; 0.9.7 hung, and turning off the monotonic clock setting cut a sleep short, so version and settings must be pinned.

## 3. Gaps

- **G1. Nobody can say what changed.** The change since v2.1.5 is only visible as a diff of more than two million lines and a changelog of over 1,300 bullets. There is no list that ties each changed module to evidence (2.1).
- **G2. No comparison of behaviour.** Tests say whether the new code does what its author expected. Nothing reports what else became different (2.3).
- **G3. No upgrade from a real old site.** The new code never opened a database that v2.1.5 wrote, on any database (2.3).
- **G4. Site tests cover one database in CI.** `OrchardTestHost` has no PostgreSQL, and SQL Server never runs in CI on `main` (2.3, 2.4).
- **G5. Site-level coverage is uneven.** By a scan of names, 72 of the 173 modules and themes are named by no integration, activation, browser or distributed test, and 138 by no browser test (section 13). 29 of the 72 already existed in v2.1.5.
- **G6. Order of turning features on is not tested in general.** Only Contact Center has an activation suite. There are 1,390 `[RequireFeatures]` attributes in `src`, each a piece of code that behaves differently by what is on.
- **G7. Results depend on the day** (2.5). No job runs the suites on another date.
- **G8. The claims of a large pull request are not tied to tests.** #1319 says every repair had a test that failed first. No record shows that someone else repeated it. Its description reports 16,236 unit tests, less than half of today's suite, so that run was on an earlier commit.
- **G9. A result goes stale on the next push.** Both large pull requests move daily.
- **G10. Pull requests are proven one by one, not together** (2.2).
- **G11. Nothing measures how good the checks are.** Nobody knows what share of real defects CI plus review finds, and this repository is public, so a test written here is visible to whoever builds.
- **G12. Fixes made on the release branch may be missing.** 23 commits of `release/2.1` have not been checked against `main` (2.1).

## 4. Definition of complete

"Three databases" means SQLite, PostgreSQL and SQL Server. Who runs: **CI** a workflow in this repository, **S** the sealed runner (5.8), **A** an agent that did not write the change, **P** a person.

| # | Done when | Who |
| --- | --- | --- |
| A1 | **Everything is on the list.** The inventory has a row for each module, each feature and each migration class of v2.1.5 and of `main`, generated by a script that fails when a module has no row. Each row links to evidence or says "not proven" with a reason | CI |
| A2 | **Any date.** The unit, activation and integration suites passed on `main` at each date of the list in 5.7 within the last three weeks, and a new test that mixes the real clock with calendar arithmetic fails the build | CI, one date a night |
| A3 | **Three databases.** All integration suites and the activation suite pass on the three databases, and a site made new and a site upgraded have the same tables, columns and indexes on each | CI, nightly |
| A4 | **Upgrades.** Every path of 5.5 ends with no error in the log, every migration at its last version, every seeded fact still readable and equal, and a second start that changes nothing. The same holds when the process is killed at 20 points of the upgrade and started again | CI, nightly |
| A5 | **No noise.** The same build compared with itself gives 0 differences in 10 runs in a row, on each database | CI |
| A6 | **Every feature turns on.** Each feature of `main` turns on alone on a new site, off and on again. 20 seeded random orders of all features that can be on together end with the same tables and the same registered services | CI, weekly |
| A7 | **Every module passes the module check** of 5.6, or its exception is listed with a reason. The number of exceptions only goes down | CI |
| A8 | **#1319's own list.** Each item has a proof that fails without the change and passes with it, checked by an agent that did not write it. An item that no automated test can prove says so, and why | A, S |
| A9 | **Every difference is sorted.** For `main`, #1319, #1558, #1706, #1711 and all together, no difference is left without a decision, and none marked "not intended" is still open when the verdict says ready | A, then P for the ones of 5.4.5 |
| A10 | **It finds defects.** Of at least 60 planted defects the system finds at least 90%, and every one marked critical. With 54 of 60, the 95% interval is 80% to 95%; the page gives the interval, not only the share. The same set is scored with today's CI and AI review alone, for comparison. The first round has 20 | S |
| A11 | **It does not cry wolf.** On at least 40 control changes that alter no behaviour, at most 2 put something in front of a person | S |
| A12 | **The checks are steady.** Each new suite passes 20 runs in a row on one commit before it may block a merge | CI |
| A13 | **Nothing sealed is public.** No marker string of the private place appears in this repository, its pull requests or its logs, and the published result holds only counts | S |
| A14 | **One page.** The verdict fits on one page, names the commits, and lists what was not checked. A person who did not follow the work can say after reading it what they are asked to decide | P |
| A15 | **It keeps up.** After a push to a pull request with a verdict, the new verdict asks a person only about new differences. A verdict for a pinned head is ready within a day | CI, measured |

## 5. Design and where the code goes

### 5.1 The parts

| Part | Where | Owner or ladder step |
| --- | --- | --- |
| Three databases, start on existing data, snapshots, schema capture, outbound call recorder | [`tests/CrestApps.OrchardCore.Testing`](../../../tests/CrestApps.OrchardCore.Testing/OrchardTestHostOptions.cs) | Step 3: add what is missing to `OrchardTestHost`. `AGENTS.md` forbids another test host |
| Old site made from the v2.1.5 packages | `tests/legacy/v2.1.5/`, outside the solution, with its own `Directory.Build.props`, `Directory.Packages.props` and `NuGet.config` | New; see 5.3 for why it cannot share a process |
| One side as its own process | `tests/CrestApps.OrchardCore.Testing.SiteProbe`: a thin program around `OrchardTestHost`. First it only writes what the site declares (02-P0-2); P4 adds a control endpoint on loopback | Step 1 on `OrchardTestHost` |
| Comparison: surfaces, noise removal, differences, report | `tests/CrestApps.OrchardCore.Testing.Comparison` (library) and `tests/CrestApps.OrchardCore.Verification` (command line: `inventory`, `sides`, `compare`, `rehearse`, `prove`, `verdict`) | New building block for tests. Neither is packed |
| Upgrade rehearsals | `tests/CrestApps.OrchardCore.UpgradeTests` | New suite on S1 |
| The check every module passes | `tests/CrestApps.OrchardCore.ModuleContractTests` | New suite; it finds modules by itself, so a new module is covered without a new test |
| Guards | [`tests/CrestApps.OrchardCore.Tests/Architecture`](../../../tests/CrestApps.OrchardCore.Tests/Architecture/DuplicatePatternRatchetTests.cs) | Same style as the ratchets there |
| Sealed checks | A private repository | New; only its rules and the format of its result are public |
| Published results | `docs/engineering/verification/` | One page per verdict |

Reused, not built: `Cms.Web`, the sample site that every side has, for the first upgrades; the virtual clock and fault points of S2 (project 09), the reference company of S3 (project 04), the access matrix and attack suites of project 09, the golden fixtures of #1558.

### 5.2 Three databases (S1)

- **Choice.** `OrchardTestHostOptions.Database` picks SQLite, PostgreSQL or SQL Server for one host. Without it, today's rule stays: SQLite, unless a variable is set. `CRESTAPPS_TEST_SQLSERVER_CONNECTION` keeps its name, because #1558 uses it. PostgreSQL gets `CRESTAPPS_TEST_POSTGRES_CONNECTION`. Both set and no choice made is an error, not a silent pick.
- **Isolation.** As for SQL Server today: one database per run, a table prefix per tenant. PostgreSQL shortens names beyond 63 bytes, so the host refuses a tenant name that would make two tables meet, and one suite also runs with a schema per tenant.
- **Existing data.** `OrchardTestHostOptions.SharedDataPath` starts a host on a folder the caller owns and does not delete it. Project 09 asks for the same option (09-P2-1). It is one option; whichever item starts first builds it.
- **Real settings.** The host turns off the document concurrency check and SQLite pooling for ordinary tests. Upgrade, restart and two-server runs set both back through `OrchardTestHostOptions.Configuration`, or they would hide what a real site sees.
- **Snapshots.** `SiteSnapshot.CaptureAsync` and `RestoreAsync` keep a whole site: the data folder (tenant settings, data protection keys, media) and the database (a file copy, `pg_dump` and `pg_restore`, or `BACKUP` and `RESTORE`). Snapshots are made in CI and passed on as artifacts. They are never committed.
- **Schema capture.** `SqliteSchemaSnapshot` moves out of the unit suite to `Testing` and gains PostgreSQL and SQL Server: columns with type, size, nullability and default, and indexes with their columns in order.
- **Containers.** CI uses service containers on Linux, as the distributed job does. PostgreSQL 17 as today, SQL Server 2022 as in #1558. A developer without Docker still runs SQLite.

### 5.3 A side is its own process

Two versions of one module have the same assembly names, and v2.1.5 needs .NET 10 and Orchard Core 3.0. They cannot live in one process, so two hosts in one test process or two load contexts were rejected. Each side is built once into `artifacts/sides/<commit>` and started as a program.

- **Sides of this repository:** a worktree of the commit, with `SiteProbe` and `Testing` of the *tool's* commit copied in, so both sides are asked in the same way. When a side lacks something the probe needs, the probe's code for that side is behind a compile symbol, never a change to the side.
- **v2.1.5:** `tests/legacy/v2.1.5` references the published packages. First try: link the source of `OrchardTestHost` there and compile it against Orchard Core 3.0. If that needs more than a handful of symbols, start the released sample site's way (`AddOrchardCms`, setup through the setup page) instead. 02-P3-1 decides, and writes down which.
- **Combinations:** `sides build main+1319+1706+1558` merges in a temporary clone in that order and stops with the list of conflicts. Resolutions are kept with `git rerere`, which finds them by the text of the conflict, so a new commit that leaves a conflict as it was does not lose its resolution. Nothing is ever pushed.
- **Both sides get the same world:** the same start date through `libfaketime`, the site time zone the browser suite uses (not UTC), the same seed, no outside network, a stub AI provider that answers from a table, an e-mail and SMS catcher, and the test payment provider.

### 5.4 Comparing two sides

#### 5.4.1 Surfaces

| Surface | Read from | Oracle for "intended" |
| --- | --- | --- |
| Features, their dependencies and categories | The running site | The pull request's text, documentation changes |
| Permissions and which default roles get them | The running site | The same. Any change here goes to a person |
| Routes with method and authorization metadata | Endpoint data source | The same, and project 09's access matrix |
| Admin menu | Rendered for an administrator, an ordinary user and a visitor | The same |
| Recipe steps with schemas, deployment steps, workflow activities | The running site and the schema exporter in `utilities` | A step that disappeared or got stricter is never intended without words |
| Background tasks and jobs with schedule and lock | The running site | |
| Public API of every packable assembly | The built assemblies, with the tool the approval tests use | A removed or changed member needs a changelog line |
| Package dependencies | Project files after restore | |
| Tables, columns, indexes | Schema capture | A migration in the diff |
| Stored records after a scenario | All document and index rows | |
| Export of the whole site, and what an import of the *old* export gives on the *new* side | Deployment plan | Old exports must still import |
| HTTP status, headers and page structure | Scenario and crawl (5.4.3) | |
| Screenshots at desktop and phone width, light and dark | Playwright | |
| E-mails, texts, webhooks and outbound calls made | The catchers | A new outbound host always goes to a person |
| Log lines at warning and above | The log | Always "not intended" unless explained |
| Cost: queries per page, time per page | Counters | Only reported. A page with over twice the queries is listed |

#### 5.4.2 Taking out the noise

Each rule is a class with its own tests, in this fixed order. There is no "ignore this path" list: a new exception is a new rule with a reason and a test that shows what it does not hide. The proof is A5: a build compared with itself gives nothing.

1. **Ids** become `{id:1}`, `{id:2}` in order of first appearance across the whole scenario, so a reference to the wrong record still shows.
2. **Times** inside the run's window become `{now}`; days computed from it become `{today+3}`. All other dates stay.
3. **Secrets and random text** (antiforgery, nonce, password hash, protected value, asset hash) become a named token. A value that should be protected and is readable shows as a difference.
4. **Order** is kept in pages and lists, because order is behaviour. It is ignored only where the contract has none: database rows, JSON object members, features.
5. **HTML** is compared as a tree: attributes sorted, whitespace joined, text kept.
6. **AI output** does not exist here: the stub answers from the table.

#### 5.4.3 Scenarios

A scenario is a small C# class that knows only HTTP and recipes, never a type of a module, so one copy runs against every side. The integration tests can't serve as scenarios, because they compile against module types. Three sorts:

- **Crawl.** For each feature set and each of three kinds of user, open every page reachable from the admin menu and from links, up to a limit per kind of page. No hand work per module, so it covers all.
- **Recipes.** Each of the 56 recipe files the modules ship is run on the feature set it needs.
- **Tasks.** Hand-written, about 60: buy and refund, subscribe and renew, invoice and pay, run a payroll, take a course, answer a survey, sign a document, open and close a ticket, load and dial a batch of activities, and so on, one for the main task of each product area. They also run on S3's reference company when project 04 has it.

Features cannot all be on in one site in a useful way, so scenarios run on about 12 named feature sets (store, invoicing, payroll, learning, surveys, help desk, field service, workforce, contact center, CRM and messaging, AI, tenants), plus one with everything that can be on together.

#### 5.4.4 Sorting the differences

- The same change on 300 pages is one difference with 300 places. Grouping is by surface, by the changed element and by the source files that both the difference and the diff touch.
- Each group gets a **fingerprint** from its normalised content. A decision is stored with the fingerprint, so a later push asks again only when the content changed.
- An agent that did not write the change proposes "intended" with a quote from the pull request, its docs or changelog, or "not intended" with the shortest steps to see it. A second agent tries to prove the first wrong. No quote means not intended.
- Not intended goes back to the author of the pull request. If it may be a security matter it goes only into the private channel of [`SECURITY.md`](../../../SECURITY.md) and appears publicly as "one item handled privately".

#### 5.4.5 What a person reads

- Every group about permissions, money, taxes, data removal, legal consent, new outbound hosts or a stricter recipe step, even when both agents agree.
- Every group where the agents disagree.
- A random 20 of the rest. If more than one of the 20 was sorted wrongly, the whole rest is read again by a different agent and a new sample is drawn.

The number of items a person reads is measured on each run. The aim is 30 or fewer for a pull request; more means that grouping needs work, not that the person should read faster.

### 5.5 Upgrade rehearsals (S1)

#### 5.5.1 Paths

| Path | From | To | Why |
| --- | --- | --- | --- |
| U1 | v2.1.5 | `main` | The path every existing site takes |
| U2, U3, U4, U5 | v2.1.5 | `main` + #1319; + #1558; + #1706; all in the chosen order | New modules start from nothing here |
| U6, U7, U8 | `main` | `main` + #1319; + #1558; + #1706 | The only path that runs the pull requests' new `UpdateFrom` steps: 7 in #1319, and in #1558 one or more in Accounts, Approvals, Assets, Inventory, CRM, Tickets and Time Tracker |
| U9 | v2.1.5, then `main` | Each pull request in the chosen order, one start in between | What a site that follows `main` does |

Every path runs on the three databases, which makes 27 rehearsals for one round. A round runs nightly for U1 and on demand for the rest.

#### 5.5.2 The old site

- Four v2.1.5 sites: **bare** (setup only), **AI**, **CRM** (contacts, activities, batches, do-not-call lists, telephony history, phone verification) and **everything** (all features that can be on together, with two tenants).
- Data goes in through v2.1.5's own recipes and managers each time, never by SQL and never as a committed database file. The released version has 18 CrestApps recipe steps for AI, MCP, A2A, CRM setup and time zones; contacts, activities, messages, chat sessions, usage and imports need code compiled against the old packages.
- The seeder writes a **facts file**: one line per thing a person would miss, such as "contact 17 may not be called since 2026-03-02" or "AI connection 3 decrypts to key K3". The new side reads the same facts through its own services and pages. This is the oracle, and somebody other than the author of the new migrations writes it.
- One site has the Dialpad feature on, because that module no longer exists. The expected result is a site that starts, says so, and keeps the call history.

#### 5.5.3 What must hold afterwards

1. The site starts; no warning or error that a new site does not also log.
2. Every data migration stands at its last version, every resumable step finished, and a second start writes nothing.
3. The schema equals the schema of a new site with the same features. Leftovers are allowed only from a list with a reason per entry.
4. Every fact holds.
5. The crawl opens every page, and an administrator's and a restricted user's permissions are what the upgrade notes say.
6. The old site's export imports into a new site of the new version.
7. Killed at any of 20 points and started again, the end state is the same.
8. Two servers starting at once end in the same state (PostgreSQL and SQL Server, with a distributed lock).
9. For #1706: a task that was turned off or rescheduled becomes a job with the same setting, also for a feature that is turned on later. Its notes require the Background Tasks feature to be on until the first start; the rehearsal does it both ways and records what a site loses otherwise.

Time and disk are measured for 1,000, 100,000 and 1,000,000 activities. There is no promise before the numbers exist.

### 5.6 The check every module passes

`main` since v2.1.5 is proven by this check, by upgrades and by the changelog's claims, not by comparing pages with v2.1.5: Orchard Core changed its major version, and 123 of the 172 modules have no old side.

It reads the module list from the running site and runs these for each module on a tenant with only that module and what it depends on:

1. It turns on; the log is clean; every service it registers can be created; every background task or job runs once with nothing to do.
2. Every admin page and front-end page answers without an error for an administrator, and is refused or absent for a user without any role, unless the module's own list says it is public. The refusal is only checked as a response here; project 09 goes deeper.
3. Each settings page saves unchanged and nothing changes; each record kind that has an editor is created, edited, listed in both layouts and deleted through its pages.
4. Settings and records export, import into a second tenant, and export equal.
5. It turns off, and on again, and still works. Orchard Core keeps the tables of a feature that is turned off and its admin never uninstalls, so nothing about removal is checked.
6. It is loaded with each optional partner in both orders: first the module, then the partner, and the other way round. The pairs come from `[RequireFeatures]`.
7. The pages pass the accessibility and UX checks at two widths.

A module that cannot do a step (it has no page, it needs an outside service) says so in one register with a reason. Modules that wrap an outside service (search engines, blob storage, maps, AI providers) run against a stand-in: the emulator or container where one exists, a recorded server otherwise. What the stand-in cannot show is listed on the verdict page.

**Orders.** All orders of 366 features cannot be run. What is run: each feature alone; each pair of the point above; and 20 seeded random orders of everything. The seed is printed, and a failing order is shrunk to the shortest one that fails.

### 5.7 Dates

- **The dates.** Tomorrow; the 28th, 29th, 30th and 31st of the next month with 31 days; the next 1 January; the first three days of a month; the next two clock changes in the United States and in Europe; 29 February 2028; today plus 45, 100 and 400 days; and one start at 23:30 UTC, so a run crosses midnight. One date per night in turn, so each comes round within three weeks.
- **How.** The clock moves for the whole process, because the framework and libraries ask the machine and not `IClock`: `libfaketime`, version and checksum pinned, loaded only into the test process, with an offset (`+90d`) and default settings. Linux only, SQLite only: a database container keeps its own clock. The browser suites join later, if the browser can be started under the same clock.
- **The guard.** `RealClockInTestsRatchetTests` keeps the list of test files that read the real clock, which may only shrink, and refuses two patterns in new code without an entry: calendar arithmetic on the real clock, and a fixed date in a test that also gives the framework's time-limited protector a fixed clock. When #1319 merges, the guard moves onto its `Ratchet` helper.
- **How a date-dependent test is repaired.** Give the code under test a fixed clock. Only when a whole site must run on real time, pick values that hold on every day and say why in one sentence.

### 5.8 Sealed checks (S4)

This repository is public. A check that sits in it can be read by whoever builds, so a good score on it proves little. The sealed place is for all projects. It is a repository of its own: encrypted files here would need their key in a job that runs builders' code.

#### 5.8.1 The place and its rules

It has to work for one maintainer: set up once, no server to keep, nothing to do each week, and one button before a verdict.

1. **A private repository** with one workflow on standard hosted runners. A builder's session never has it attached. Sessions that share one GitHub account or app installation may be able to add any repository of it, so the repository belongs to an owner whose installation builders' sessions do not have (section 9). If that can't be arranged, every score says "sealed by rule, not by access".
2. **Who writes is not who builds.** Commits carry the human author, so authorship cannot show who did what. Each pack names the session that wrote it, and the runner prints it beside the pull requests of the code it checks, for the person who starts the run.
3. **The code under test is not trusted with the checks.** One step builds it, with the package feeds and without the pack. The next runs it in a container that reaches only its database, without the pack mounted; the driver outside talks to it over HTTP or a pipe. A pack that must run inside the process is marked "weak seal" on the score.
4. **Only counts leave.** Suite, version of the pack, commit, passed and total per broad area, false alarms. An area with fewer than five checks is merged into "other". Logs, names and failing inputs stay.
5. **One scored run per commit**, logged. Asking again and again with small changes would leak the answers.
6. **A failure is explained once, in words**, as a user would describe the symptom, without the check. That check then counts as open, moves to the public suite, and is replaced.
7. **Every file has a marker string.** A weekly job of the private repository searches this one, its pull requests and its workflow logs for any of them.
8. **Large or personal material** (audio, documents from a real business) goes to private storage that the repository only points to, with a deletion date.

#### 5.8.2 The runner's contract

- A pack is a folder with `pack.json`: `id`, `project`, `version`, `writtenBy` (session), `kind` (`cases`, `scenario`, `planted`, `corpus`), `seal` (`full` or `weak`), `image` or `command`, `needs` (databases, a model key), `areas`.
- The command gets the commit, the address of the running side or the path of the build, and an output folder. It writes `score.json` with counts and `private/` with everything else.
- The runner checks `score.json` against a schema with only numbers and the declared area names, so a pack cannot leak by mistake.
- Projects 01 and 04 to 12 supply their own packs in this form. This project supplies the place, the runner, the rules, a template and one example. Until it exists, a project keeps its held-back cases with someone who does not build, and says so beside the score.

#### 5.8.3 Planted defects

- **Form.** A small patch, the area, how severe, one sentence on what a user would see, and a **witness**: a private test that passes without the patch and fails with it. A patch whose witness no longer fails, or that no longer applies or compiles, is retired and replaced.
- **Sorts.** Half are new and look like real mistakes: a filter left out, a rounding in the wrong place, a missing migration step, a feature that works only when turned on second, a page that shows the wrong time zone, an export that drops a field. Half are repairs from this repository's history taken back out. A quarter sit in upgrade and database code.
- **Controls.** At least 40 changes that alter no behaviour: renames, moved methods, a different but equal query.
- **Score.** Found means that the report names the right area and what is seen, without knowing the patch. Recall comes with its 95% interval (Wilson), in total and by sort; false alarms from the controls. The same set is run through today's CI and today's AI review alone.
- **Rounds.** The first has 20 defects and 15 controls, so that a first score comes early (18 of 20 found is an interval of 70% to 97%); the second fills up to 60 and 40. After that a quarter of the set is replaced each round. Public planted defects (the ones projects 07 and 09 keep in the open) are never counted here.

### 5.9 Proving a claim

For each item in a pull request's own list:

| Kind | How | When |
| --- | --- | --- |
| **Outside** | A scenario that knows only HTTP and recipes fails on the base and passes on the branch | Preferred, because the same test runs on both |
| **Taken back** | On the branch, the item's change to the source is taken back while its tests stay. At least one of them must fail for the reason the item gives | When the test needs types the base does not have |
| **Weakened** | On the branch, the deciding line is changed by hand to the wrong thing (`<` for `<=`, a check that always answers yes) and a test must fail | When a change cannot be taken back alone |
| **Read** | A second agent reads the code against the claim, with a written argument | Only when nothing can run, for example a live call. Shown as "read, not run" |

A guard (an architecture test) is proven by adding one offending file and seeing it fail.

Manifests and logs of proofs stay out of this repository and its public workflows until the pull request merges, for every pull request. What is public is the count: proven, read, not proven.

Where an item turns out to have no test that fails, the missing test is offered to the pull request's author as a patch. Nothing is pushed to someone's branch without a yes (section 9).

### 5.10 Order of merging, and a verdict on something that moves

**Recommended order: #1711 at any time; then #1319, #1706, #1558.**

- #1711 is small and conflicts with none of the large ones.
- #1319 changes 117 of the 172 existing modules. While it is open, every other comparison is made against code that is about to change. It also brings guards that later pull requests should meet, not the other way round.
- #1706 changes how all background work runs and moves Orchard Core. Doing it before #1558 means that the PSA platform is rehearsed once on its final base, and its ten new background tasks become jobs in its own pull request.
- #1558 is mostly new modules, so it can wait with the least conflict: 13 files with #1319 and 12 with #1706 today. After both have merged it has 23 to resolve (2.2).

Before #1558 can enter the merge queue, its full run has to fit in the queue's 60 minutes (2.4): split the integration job, or raise the limit.

Rejected: #1558 first (the largest change would then be proven twice), and one merge of all together (nothing could be traced to its cause).

**Two verdicts for each large pull request.** The first (P0) uses today's suites, a list of what each side declares, one upgrade on SQLite and ten proofs. It can say "not ready" at once; otherwise it says "not finished" and names what is open. The full one (P6, P8) comes from the tools of P1 to P4. #1319 and #1711 need not wait for it: once every suite passed on the head and the first verdict found nothing that stops them, they can merge, because the others wait for them; the full verdict then runs on `main` (P6). #1706 and #1558 change stored schedules and data in more places, so their upgrades on three databases (02-P7-1, 02-P8-5) come first.

**A verdict belongs to two commits**, the head and the base. After a push:

1. The quick part runs always: static surfaces, schema, unit suites, the rules of the combination.
2. An **impact map** (changed file → project → modules that depend on it → feature sets and scenarios) picks which comparisons and rehearsals run again. A change to `src/Core`, a shared package version or the tool itself reruns everything.
3. Decisions are carried by fingerprint. The page shows "new since the last verdict" first.
4. If the head moves again, the run finishes for the pinned commit and says how many commits have come since. A verdict that is behind is shown as behind, never as valid.
5. The last full run is on the exact commit that enters the merge queue, with all skipped parts included.

### 5.11 Flaky tests

- A test that both passes and fails on one commit is flaky. It is a defect of the test or of the code, and is recorded with the run, the machine and the seed.
- No blanket retry. A failed test is run again once, alone, only to label it; the job stays red.
- A test that is flaky twice in 14 days moves to `tests/quarantine.json` with an owner and an issue. It still runs and reports, without blocking. At most 10 tests may be there; the eleventh blocks. An entry older than 30 days blocks too.
- A failure on a date (5.7) is not flaky. It is repaired, never quarantined.
- New suites advise at first, because a noisy gate is switched off. They earn the right to block with 20 clean runs in a row (A12).

### 5.12 What the runs cost

Measured first, limited after. For each lane the workflow writes runner-minutes, wall time and artifact size to its summary, and a weekly job collects them. Today's base line is 228 runner-minutes for a full run (2.4). The proposed ceilings, to confirm with the first measurements:

| Lane | When | Proposed ceiling of added runner-minutes |
| --- | --- | --- |
| Static surfaces, guards | Every push | 10 |
| Module check for changed modules | Every push | 20 |
| Three databases, U1, one date, the combination of 02-P0-6 | Nightly | 400 |
| Full comparison and rehearsals of one pull request | Label `verify`, or by hand | 400 |
| All features alone, 20 orders | Weekly | 600 |
| Sealed run | One per scored commit | Counted apart, since minutes of a private repository are metered |

When a lane passes its ceiling, it is made cheaper or moved to a slower rhythm. Checks are not dropped silently: the verdict page says what did not run. The Actions cache holds 10 GB and the NuGet folder about 2.4 GB of it, so sides and snapshots are artifacts with short retention, not cache entries.

### 5.13 The verdict page

One page, in this order. 02-P0-4 writes the first one by hand; 02-P4-9 makes it from data:

1. **The answer** in one sentence, with the commits and the date.
2. **What you are asked to decide**: at most ten lines, each with a link to before and after.
3. **What users will notice**, as sentences: the intended changes in behaviour, grouped by area.
4. **What was found and what happened to it**: found, repaired, open; items handled privately only as a number.
5. **What was run**: databases, upgrade paths, modules, dates, scenarios, items of the pull request's list proven, read and not proven.
6. **What was not checked**, and what it would take.
7. **How far to trust this**: planted defects found with the interval, false alarms, and how many decisions a person sampled.

## 6. Work

The first verdicts come first: 02-P0-1 to 02-P0-6 need no other item outside P0, no private repository and no new database. P1 (databases) and P2 (sealed checks) serve other projects and start beside them. P3 needs P1; P4 can start with P1 half done; P5 to P8 are the use of P3 and P4. Within a phase, items without a stated need can run in parallel.

**First pass.** The cheapest set that would catch most defects that break a release, in this order; the rest of the plan follows it and is not a condition for merging #1319, #1706 or #1558:

| Step | What | Items |
| --- | --- | --- |
| 1 | The date test repaired, and full CI on #1319 | 02-P0-1, and the label asked for in 02-P0-4 |
| 2 | An upgrade from v2.1.5 with data, on SQLite | 02-P0-3 |
| 3 | What each side declares, compared, and first verdicts | 02-P0-2, 02-P0-4, 02-P0-5, 02-P0-6 |
| 4 | The existing suites on a second database | 02-P1-1, 02-P1-6, 02-P1-7 |
| 5 | Every feature alone, off and on again, and together; every admin page opened and its errors listed | 02-P1-5, 02-P5-2, 02-P5-19 |

Sealed defects (P2), screenshot comparison and the changelog ledger (02-P5-12 to 02-P5-14) wait until this pass is done.

### P0 First verdicts and true ground

Goal: an early answer on #1319, #1558 and their combination; then a `main` that is green on any date, and a list of what must be proven. Entry: none. Exit: two published first verdicts, `main` passes on the dates of 5.7 except for listed items, and the inventory is published.

- **02-P0-1 Repair the renewal test that fails on some days** (size S)
  - Built: the repair is on `main`, a whole amount per day. The theory over 1,461 days wasn't added, because the price holds by construction. 02-P0-7 still has to prove it under a moved clock.
  - Build: in `AgreementBillingTests`, #1706's repair without its change to a job: a price that is a whole amount per day of the month the renewal starts in. It holds by construction, where #1558's price holds by search. Tell both authors, so that only one repair remains; if either pull request merges first, close this item.
  - Checks: a theory computes the first partial month for each of the 1,461 days from 2026-01-01 to 2029-12-31 and none ends in an amount the provider treats specially, while 300 does on 58 of them; the integration job reaches and passes the three suites after Agreements. 02-P0-7 later proves it under a moved clock. Do this before 31 December, the next failing day.
- **02-P0-2 What two sides declare, side by side** (size M)
  - Build: the first form of `SiteProbe`: started in a worktree of a side, it sets up one tenant on SQLite, turns on every feature that can be on together, and writes sorted JSON files: features with their dependencies, permissions with default roles, routes with methods and authorization metadata, admin menu, recipe and deployment steps, workflow activities, background tasks, tables with columns and indexes, public API of the built CrestApps assemblies, warnings in the log. `Verification declared <a> <b>` prints the differences by kind. A feature that can't be turned on is listed with its error.
  - Checks: `main` against itself gives nothing; a sample branch that renames a permission, drops a route and adds a column gives exactly those three; run on #1319 it shows 2 new features and on #1558 it shows 37.
- **02-P0-3 First upgrades on SQLite** (size M)
  - Build: `tests/legacy/first-upgrade.ps1`: builds the sample site `Cms.Web` of tag v2.1.5 (.NET 10 SDK) and of `main`, sets each up, fills them through their own recipes and pages, copies the data folder, and starts it with `main`, #1319 and #1558. It writes 30 facts before (records, a setting, a protected key, users and roles) and reads them after. P3 replaces the script and keeps the facts.
  - Checks: v2.1.5 to `main`, `main` to #1319 and `main` to #1558 each end with every data migration at the version a new site has, every table with at least the rows it had, no error in the log and each admin menu page answering; a copy with one fact changed by hand is reported.
- **02-P0-4 First verdict on #1319** (size L; needs 02-P0-2, 02-P0-3)
  - Build: ask the maintainer for the `full-ci` label, so that Windows, browser and distributed suites run on its head. A manifest of each item in the PR's own list with its files and tests, made by an agent that did not write it. The declared differences, sorted by hand. Ten items from different areas proven by taking the change back (5.9). The page of 5.13, with "what was not checked" filled in. It is large: the review documents of #1319 number about 90 findings, and it changes about 1,600 files under `src`. Where the manifest is kept until the merge (5.9) has to be settled first (Q5).
  - Checks: no item of the list is missing from the manifest; each changed file of `src` belongs to an item, to "merge from `main`" or to "not on the list", which goes to the author as questions; a second agent repeats three of the ten proofs; no declared difference is unsorted.
- **02-P0-5 First verdict on #1558** (size M; needs 02-P0-2, 02-P0-3)
  - Build: a ledger with a row for each "Done when" of `docs/engineering/psa/psa-implementation-guide.md`, each line of the pull request's description and each documentation page it adds, filled where an existing test proves it. The declared differences twice: with the PSA features off (the 40 existing modules it changes) and on. Its integration suite on SQL Server in a local container, because its CI job runs only after a push to `main`. The page, which says whether its full run fits the merge queue's 60 minutes.
  - Checks: rows come from a script; with the PSA features off, every new menu entry, permission default or table is explained by the pull request or listed as a question; a second agent repeats 20 rows.
- **02-P0-6 The recommended order, merged every night** (size M)
  - Build: `tests/merge-rehearsal.ps1 main 1319 1706 1558`: merges in a temporary clone, applies kept resolutions (`git rerere`; the first ones, for the 47 conflicted files of 2.2 in this order, are made here), then build, unit suite and guards; a workflow by hand and nightly that lists conflicts per pair and since when. It pushes nothing. 02-P4-1 takes the merging over.
  - Checks: the conflict counts of 2.2 come out for the heads named at the top; a failing guard on the combination names the pull request that has to act; a resolution is not applied to a conflict whose text changed, and the file is listed.
- **02-P0-7 Run the suites on other dates** (size M; needs 02-P0-1)
  - Build: `tests/run-at-date.ps1 -Offset 90d -Suite unit|activation|integration` (loads the pinned `libfaketime`, checks its checksum, starts with a five-line self-test for date and delay, and runs in the normal build folder) and a workflow `date_shift.yml`, by hand and nightly, with the dates of 5.7.
  - Checks: the self-test fails on version 0.9.7, which hangs, and on a wrong offset; with 02-P0-1 taken back, the integration run at the 28th of a 31-day month fails that test; the unit run at 90 days has no failure (2.5); the summary lists failures by date.
- **02-P0-8 Repair what the other dates show** (size M; needs 02-P0-7)
  - Build: repairs by the rule of 5.7, expected mostly in the site suites, since the unit suite had none at 90 days. If there are more than about 15, split by area. The stale comment in `InvoiceDeliveryTests` goes too.
  - Checks: all dates pass; each repaired test is shown failing at its date before the repair. A failure that comes from product code is not repaired in the test but filed for its owner.
- **02-P0-9 Guard against new date-dependent tests** (size S; needs 02-P0-8)
  - Build: `RealClockInTestsRatchetTests` with an allowlist and the two refused patterns; a paragraph in "Testing Practices" of `AGENTS.md`.
  - Checks: adding `DateTime.UtcNow.AddMonths(1)` to a listed file fails; removing a use without lowering its entry fails; the guard's own examples include the renewal test as it was.
- **02-P0-10 Inventory of the unreleased change** (size M)
  - Built: `tests/CrestApps.OrchardCore.Verification` and its tests. #1321 and #1781 are in the inventory too. At 159a3d2b it gives the modules and features of 2.1 (one feature more: the theme's). It finds 76 modules that no test on a site names, where section 13 has 72. Addresses, BusinessDocuments, Commerce, SignalR and Taxation are added here, because their site tests use only their Abstractions or Core library. Workforce.ContactCenter isn't one, because the activation suite turns on two of its features by ID. By kind of test it finds 58 integration, 53 activation and 32 browser where section 13 has 64, 52 and 35. Migrations are counted as classes here and as files in 2.1. CI runs the check as a warning (A12); it isn't required yet. The JSON isn't committed, because it is 3 MB.
  - Build: `Verification inventory --from v2.1.5 --to <commit>`: modules (new, changed, gone), features, migration classes with their versions, recipe steps, permissions declared, public types, and per module the tests that name it. Output `inventory.json` and one Markdown table in `docs/engineering/verification/main-since-2.1.5.md`.
  - Checks: it gives the figures of 2.1 for the same commits, or the difference is explained in this plan; a made-up module without a row makes it fail; a run on #1319 and #1558 works too.
- **02-P0-11 Fixes of the release branch** (size S)
  - Built: [the table](../verification/release-2.1-fixes.md). None is missing.
  - Build: a table of the 23 commits that v2.1.5 has and `main` does not: the pull request on `main` with the same change, or "replaced by", or "missing". For each missing one, a pull request to `main` with its test.
  - Checks: for each row the behaviour, not the title, is checked on `main`; the table is part of the inventory.
- **02-P0-12 Flaky tests: count, label, quarantine** (size S)
  - Build: `tests/quarantine.json`, its reader for the xUnit suites, the single labelled re-run, and a weekly job that reads the last 200 runs and lists tests that both passed and failed on one commit.
  - Checks: a deliberately random test in a sample project is labelled, keeps the job red, and after an entry reports without blocking; an eleventh entry or an entry of 31 days fails.

### P1 Three databases (S1)

Goal: any suite runs on any of the three databases, and a site can be kept and started again. Entry: none. Exit: the nightly run is green on the three databases or each failure has an owner.

- **02-P1-1 PostgreSQL in the test host** (size M)
  - Build: `OrchardTestHostOptions.Database`, `CRESTAPPS_TEST_POSTGRES_CONNECTION`, a database per run with a prefix per tenant, disposal, the name length check, `Npgsql` in [`CrestApps.OrchardCore.Testing.csproj`](../../../tests/CrestApps.OrchardCore.Testing/CrestApps.OrchardCore.Testing.csproj), and the sentences in `AGENTS.md` that say "SQLite or SQL Server".
  - Checks: one small suite of the host itself runs on all three in one process; existing suites are unchanged without variables; both variables set and no choice is an error; a killed run leaves a database that the next run's clean-up removes after a day.
- **02-P1-2 Start on existing data** (size S; needs 02-P1-1)
  - Build: `SharedDataPath` and a restart (`StopAsync`, then a new host on the same folder and database). Agree with project 09 (09-P2-1): one option, built once.
  - Checks: set up a site, write a record and a protected value, stop, start: the record is there, the value decrypts, a signed-in cookie still works. The folder is not deleted.
- **02-P1-3 Schema capture for three databases** (size M; needs 02-P1-1)
  - Build: `SqliteSchemaSnapshot` moves to `Testing` as `SchemaSnapshot` with three readers; its present users follow.
  - Checks: a column that differs only in length, nullability or default shows on each database; existing users stay green; the text of one database never depends on row data.
- **02-P1-4 Site snapshots** (size M; needs 02-P1-2)
  - Build: `SiteSnapshot` capture and restore for three databases, as one archive with a manifest (side, commit, features, checksum).
  - Checks: restore on another machine and folder starts; ten restores in a row are equal; restoring onto a database with other tables is refused.
- **02-P1-5 Shared catchers** (size S)
  - Build: `HttpEgressRecorder` moves to `Testing`; an option refuses every outside host not named; an e-mail and SMS catcher that tests can read.
  - Checks: the activation suite is unchanged; a test that calls an outside host fails with the host's name; in CI the job also runs once without network.
- **02-P1-6 Nightly run on PostgreSQL and SQL Server** (size M; needs 02-P1-1)
  - Build: `databases.yml` with service containers: all integration suites and the activation suite on both, the Tenant Hierarchy provisioning tests with their variables set, and the Surveys tests of the unit suite that now need LocalDB pointed at the container.
  - Checks: the number of tests run equals the number on SQLite, minus a printed list of those that are about SQLite only; nothing is skipped for a missing connection.
- **02-P1-7 Work off what the two databases show** (size M; needs 02-P1-6)
  - Build: test-side repairs here; product defects as issues with the smallest failing test, in batches by module. Split when a batch is larger than M.
  - Checks: the nightly run is green, or each red test has an issue and an owner.
- **02-P1-8 New equals upgraded, for every migration chain** (size M; needs 02-P1-3)
  - Build: for each migration class with an `UpdateFrom` step, build the tables from the class's first version where the code still shows it, walk the chain with `MigrationChainRunner`, and compare with a new site.
  - Checks: runs on three databases; classes whose first version can't be rebuilt are listed and left to P3; removing one step of a sample migration makes it fail.

### P2 Sealed checks (S4)

Goal: a private place with a runner that gives only scores, and a first measurement. Entry: the maintainer made the private repository (section 9); 02-P2-1 does not need it. Exit: a project's pack can be scored, and the base line of today's checks is known.

- **02-P2-1 Rules, in public** (size S)
  - Build: `docs/engineering/verification/sealed-checks.md`: 5.8.1 as rules, how to hand in a pack, what a score means, how a failure is explained.
  - Checks: an author from another project reads it and says without help what they must deliver; it reveals no pack.
- **02-P2-2 Runner and pack contract** (size M; needs 02-P2-1; private repository)
  - Build: one workflow, started by hand with a commit and a pack: `pack.json` and `score.json` schemas, the build step and the closed container, the log of scored runs, the refusal of a second run for one commit, an example pack of ten cases.
  - Checks: code under test that tries to read the pack, reach an outside host or write to the score fails to; a pack that writes a case name into `score.json` is refused; a forced repeat gives the same score.
- **02-P2-3 Publishing a score, and custody** (size S; needs 02-P2-2)
  - Build: a table of scores in `docs/engineering/verification/`, changed by an ordinary pull request with the runner's counts, so no app and no token is needed; marker strings and the weekly search.
  - Checks: a small area is merged into "other"; a marker put into a test pull request is found by the next search and the pack is marked as open.
- **02-P2-4 Planted defects: format and scoring** (size M; needs 02-P2-2)
  - Build: patch, witness and control formats; apply, build, run a detector, judge; Wilson interval; retirement of patches that no longer work. A detector is any command that ends in a list of findings, so CI, an AI review, the comparison or project 09's suites can each be scored.
  - Checks: with a detector that finds everything, nothing or a known half, the score is right; a finding in the right file that describes something else does not count as found.
- **02-P2-5 The first 20 defects** (size M; needs 02-P2-4; written by an author who builds nothing in P0, P1, P3 or P4)
  - Build: 20 defects and 15 controls as 5.8.3 describes, across at least 12 modules, 5 of them in migrations, databases or order of features.
  - Checks: every witness fails with and passes without; every patched tree builds without warnings; a second author confirms by reading and by running that no control changes behaviour, and that each defect is something a user would notice.
- **02-P2-6 Base line** (size S; needs 02-P2-5)
  - Build: today's CI and today's AI review on the set.
  - Checks: the score with its interval is published, by sort. It does not name a defect.
- **02-P2-7 The full set** (size L; needs 02-P2-6)
  - Build: up to 60 defects and 40 controls, across at least 25 modules, 15 of them in migrations, databases or order; the mix follows what the first round taught (too easy, too hard).
  - Checks: as 02-P2-5; the base line is repeated on it.
- **02-P2-8 Sealed scenarios for this project** (size M; needs 02-P2-2, 02-P4-7)
  - Build: 30 scenarios and 10 seeded old sites that are not in the public library, for the comparison and the upgrades.
  - Checks: they pass on `main` compared with itself; the author did not write 02-P3-2 to 02-P3-6 or 02-P4-7.

### P3 Upgrade rehearsal (S1)

Goal: a real v2.1.5 site, upgraded, with everything still there. Entry: 02-P1-4. Exit: U1 is green on three databases.

- **02-P3-1 Make a v2.1.5 site from packages** (size M; needs 02-P1-4)
  - Build: `tests/legacy/v2.1.5` with isolated build files, .NET 10, Orchard Core 3.0.x from nuget.org; the bare site and the everything site; a snapshot of each on three databases. Decide linked `OrchardTestHost` or plain setup (5.3).
  - Checks: the site answers with version 2.1.5 packages only (listed from the running process); every one of the 75 features is on in one of the sites or listed with why not; two builds give equal snapshots after noise removal.
- **02-P3-2 Seed: AI** (size M; needs 02-P3-1)
  - Build: the facts of 02-P0-3, and connections with keys, deployments, profiles, templates, tool instances, data sources, MCP and A2A connections, prompts and resources, chat sessions with extracted data and metrics, chat interactions, documents, memory, usage. Facts file.
  - Checks: at least one record for each stored kind that v2.1.5 has in these modules, checked against its index and document types; facts are written by an author who did not write the AI migrations; keys are random per run.
- **02-P3-3 Seed: CRM, telephony and the rest** (size M; needs 02-P3-1)
  - Build: contacts with several addresses and preferences, campaigns, groups, subjects, dispositions, endpoints, activities in each status, batches in each state, messages, do-not-call lists, telephony interactions and user tokens, phone verification, content access rules, content imports and exports, time zone map, users with display names, role pickers. Facts file. Dialpad on in one site.
  - Checks: as 02-P3-2; and at least one record that stands in the middle of something, such as a batch half loaded, a paused import, an unfinished call.
- **02-P3-4 Upgrade and judge** (size L; needs 02-P3-2, 02-P1-3, 02-P1-5)
  - Build: `tests/CrestApps.OrchardCore.UpgradeTests` with the rules 1 to 6 of 5.5.3, for a path given as data. The facts reader for the new side.
  - Checks: with a migration step removed from the new side on purpose, the rehearsal fails and names the module; with a fact changed in the snapshot, it names the fact; allowed leftovers without a reason fail.
- **02-P3-5 U1, and what it shows** (size M; needs 02-P3-4, 02-P3-3)
  - Build: the nightly job on three databases, issues for product defects with the shortest case, repairs of the rehearsal itself.
  - Checks: green, or each failure has an owner. Every sentence in the changelog that tells a site owner to do something before or after the upgrade is done once, and once left out, and the result of leaving it out is written down.
- **02-P3-6 Killed, repeated, two servers** (size M; needs 02-P3-5)
  - Build: rules 7 and 8: stop the process at 20 seeded points (after a commit, between tenants, inside a long copy step), start again; two processes at once on one database with Redis locks. S2's fault points where they exist, a process kill otherwise.
  - Checks: the end state equals the state of an undisturbed upgrade; a site without a distributed lock is reported as not supported, not as passed.
- **02-P3-7 Paths from `main`** (size S; needs 02-P3-4)
  - Build: a site of `main` with the data of the shipped sample recipes, S3's company later; paths U6 to U9 as data.
  - Checks: a counter shows that every `UpdateFrom` step added by the pull request ran at least once with rows in its tables.
- **02-P3-8 Upgrade at size** (size S; needs 02-P3-5)
  - Build: a generator for 1,000, 100,000 and 1,000,000 activities with their contacts and messages in the old site; time, disk and longest lock per database.
  - Checks: numbers in `docs/engineering/verification/`; a step that holds a table for longer than the request timeout of a default site is filed.
- **02-P3-9 Upgrade page for site owners** (size S; needs 02-P3-5)
  - Build: one page in the documentation: what to do before, what changes by itself, what to do after, how to go back (restore), made from what U1 showed. Not a release step.
  - Checks: an agent that has only this page upgrades the everything site by hand and reports each place where it had to guess.

### P4 Comparison

Goal: two sides in, sorted differences and a page out. Entry: 02-P1-2. Exit: A5 holds, and one real pull request of ordinary size was compared from start to end.

- **02-P4-1 Sides and the probe** (size M; needs 02-P0-2, 02-P0-6, 02-P1-2, 02-P1-5)
  - Build: a control endpoint for `SiteProbe`, `Verification sides build <commit|main+N+M>`, worktrees and the merge of 02-P0-6, the artifact with its manifest, the shared world of 5.3 with the stub AI provider.
  - Checks: base and branch run at once; building the same commit twice gives probes that report the same; a conflict stops with the list of files; no push and no change to the caller's checkout.
- **02-P4-2 Noise removal and differences** (size M)
  - Build: `Comparison` library: the rules of 5.4.2, grouping, fingerprints.
  - Checks: for each rule a pair that must be equal and a pair that must not; a reference to a different record with the same shape shows; removing any one rule makes the self-comparison fail, so no rule is decoration.
- **02-P4-3 Static surfaces** (size M; needs 02-P4-1, 02-P4-2)
  - Build: the surfaces of 02-P0-2 for each of the 12 feature sets and three databases, through the noise rules and grouping; schemas of recipe and deployment steps from the exporter in `utilities`; jobs; package dependencies. No new public API baselines.
  - Checks: compared with the 20 approved baselines, the API reader agrees; a sample branch that renames a permission, drops a route and makes a recipe property required gives exactly three groups; the text differences of 02-P0-2 for the same pair are all there.
- **02-P4-4 Crawl** (size M; needs 02-P4-1, 02-P4-2)
  - Build: the crawl of 5.4.3 with limits per page kind, three kinds of user, HTML trees, status and headers; it never submits a form and never follows a link that changes something.
  - Checks: the list of page kinds visited covers every admin route that takes no required value and at least 80% of the others on the 12 feature sets, with the rest listed; two crawls are equal.
- **02-P4-5 Data, exports and messages** (size M; needs 02-P4-1, 02-P4-2)
  - Build: document and index rows after a scenario, whole-site export, the old export into the new side, e-mails, texts, webhooks.
  - Checks: a field that is saved but no longer indexed shows; an old export with a renamed step shows as "old exports no longer import".
- **02-P4-6 Screenshots** (size M; needs 02-P4-4)
  - Build: pictures by `SitePage` at two widths and two color schemes for pages whose tree changed plus a fixed list of 100; comparison with a tolerance for smoothing, with masks only where a noise rule already applies; before, after and marked picture side by side.
  - Checks: fonts and animations are fixed, so a self-comparison is empty; a changed margin of 4 pixels and a lost icon are found.
- **02-P4-7 Scenario library** (size L; needs 02-P4-1)
  - Build: `IComparisonScenario`, the 12 feature sets, the 56 recipes, and the first 25 tasks. Split at 25; the other 35 are 02-P4-8.
  - Checks: each task ends in at least one stored record, one page and one message or export that is compared; each runs on three databases on `main`; none references a module's assembly.
- **02-P4-8 The other scenarios** (size L; needs 02-P4-7)
  - Build: 35 more tasks, so that each product area of the user manual has one.
  - Checks: as 02-P4-7; a table maps manual sections to scenarios.
- **02-P4-9 Sorting and the page** (size M; needs 02-P4-2)
  - Build: the decision file, the two-agent routine with its instructions, the sample for a person, `Verification verdict` for the page of 5.13, pages of before and after as an artifact.
  - Checks: on a sample branch with ten intended and five other changes, all five are sorted as not intended; a decision survives a push that does not touch it and is asked again after one that does; the page of the sample fits on one printed page.
- **02-P4-10 Workflow and impact map** (size M; needs 02-P4-3, 02-P4-9)
  - Build: `verify.yml`, by hand and with the label `verify`; the impact map; "commits behind"; costs in the summary. It has no write access and no secret, because it builds a pull request's code. The agents' sorting runs in a session that reads its artifact, not in this workflow.
  - Checks: a change to one module runs its scenarios and those of its dependents only; a change to `src/Core` runs all; for 10 merged pull requests from history, the partial run finds everything the full run finds.
- **02-P4-11 First real use, and the first score** (size M; needs 02-P4-4 to 02-P4-6, 02-P4-10)
  - Build: #1711 compared from start to end; then the planted set with the comparison as detector; repairs of noise and blind spots.
  - Checks: A5. If 02-P2-6 is done, the score beside its base line; if not, 02-P9-3 gives the first one, so that no merge waits for the sealed sets. A class of defects that is missed gets a new surface or scenario, never a hint from the sealed set.

### P5 `main` since v2.1.5

Goal: each unreleased module has evidence. Entry: 02-P0-10, 02-P1-1. Exit: A6 and A7, and a verdict page for `main`.

- **02-P5-1 Measure site coverage while tests run** (size S; needs 02-P1-1)
  - Build: `OrchardTestHost` writes which features were on in each tenant and which routes were called; a report joins it over all suites.
  - Checks: it replaces the scan of names in section 13; a feature that came along as a dependency is shown as "on, not used" when none of its routes or tasks ran.
- **02-P5-2 Every feature alone, off, and on again** (size M; needs 02-P1-5)
  - Build: `ModuleContractTests` point 1 and 5 of 5.6 over the live list of features, spread over jobs like the unit suite.
  - Checks: the number of features tested equals the number of the inventory; a module added without a test appears by itself.
- **02-P5-3 Orders** (size M; needs 02-P5-2)
  - Build: point 6 of 5.6 (pairs from `[RequireFeatures]`, both orders) and 20 seeded orders, with shrinking.
  - Checks: a sample pair of features that works only in one order is found and shrunk to those two; end states are compared by schema, registered services and menu.
- **02-P5-19 Open every admin page** (size M; needs 02-P5-2)
  - Build: a run that signs in as an administrator on a site with the features of one group on, follows the admin menu and every link of a list or detail page once, and records the status, the server log and the browser's console for each page; once on an empty site and once on the upgraded site of 02-P0-3. It needs no comparison tool. 02-P5-4 builds on it.
  - Checks: a page made to throw, a view made to miss a shape and a script error are each reported with the page and the module; the number of pages opened per module is printed, and a module with menu entries and no page opened fails the run.
- **02-P5-4 Pages, settings, records, export** (size L; needs 02-P5-19, 02-P4-4)
  - Build: points 2, 3, 4 and 7 of 5.6 and the register of exceptions.
  - Checks: every exception has a reason, and the register may only shrink; a sample module with a field missing from its export fails; both list layouts are driven.
- **02-P5-5 Store modules without a site test** (size L; needs 02-P5-4)
  - Build: a main-task test over HTTP and a journey each for Checkout.MailingLists, Downloads, Fulfillment, PayLater, PointOfSale, Receipts, Reviews. Journeys: `Commerce/*` in the site browser suite.
  - Checks: each test names the documentation sentence it proves; taking out the deciding line makes it fail.
- **02-P5-16 Selling and membership modules without a site test** (size L; needs 02-P5-4)
  - Build: the same for Classifieds, Fundraising, Marketing, Marketplace, Markets, Memberships. Journeys: `Commerce/*`.
  - Checks: as 02-P5-5.
- **02-P5-6 Field service, workforce and people** (size M; needs 02-P5-4)
  - Build: the same for Bookings, Dispatch, OrTools, Workforce.ContactCenter, Tickets.ContactCenter, Consent, Wizard. Journeys: `FieldService/*`, `Bookings/*`.
  - Checks: as 02-P5-5. Forecast and schedule quality belong to project 12.
- **02-P5-7 CRM and messaging** (size M; needs 02-P5-4)
  - Build: the same for Omnichannel.Sms, Omnichannel.EventGrid, Outreach, MailingLists.Mailchimp, PhoneNumbers, PhoneNumbers.Verifications, against recorded servers.
  - Checks: as 02-P5-5. Calling rules belong to project 07.
- **02-P5-8 AI chat, documents and memory** (size L; needs 02-P5-4)
  - Build: the same for AI.Chat.Interactions, AI.Documents with its readers, AI.Memory, AI.Prompting, AI.WebMcp, AI.FileSources.Ftp and .Sftp, NLWeb, with one stub AI provider.
  - Checks: as 02-P5-5. Answer quality belongs to project 04.
- **02-P5-17 AI providers** (size M; needs 02-P5-4)
  - Build: one shared test per contract (chat, embedding, speech) for AI.Chat.Claude, AI.Chat.Copilot, AzureAIInference, OpenAI, OpenAI.Azure, Ollama, Cartesia, ElevenLabs, against stub servers that speak each provider's format.
  - Checks: the same cases pass for each; a stub that answers with an error, slowly, or half a stream gives the message the docs promise.
- **02-P5-9 Search and vector adapters** (size M; needs 02-P1-6)
  - Build: one shared test per contract (index, search, vectors), run against PostgreSQL, Elasticsearch and Lucene in CI and Azure AI Search as a recorded server.
  - Checks: the same cases pass for every adapter of a contract; recorded servers note when and from what they were recorded.
- **02-P5-18 Storage and map adapters** (size M; needs 02-P5-4)
  - Build: blob storage through its emulator (ContentTransfer.Azure, ProtectedFiles.Azure, DncRegistry.Azure, AI.Documents.Azure, Omnichannel.Messaging.Azure); Azure Maps, Google Maps and OSRM as recorded servers, one shared test for geocoding and one for routes.
  - Checks: as 02-P5-9.
- **02-P5-10 Platform modules** (size M; needs 02-P5-4)
  - Build: the same for ContentFields, ContentTransfer.OpenXml, DataConnectors with SqlServer, ExchangeRates, Plaid, Reports.OpenXml and .Pdf, Roles, SiteResources, TimeZones.
  - Checks: as 02-P5-5.
- **02-P5-11 Old recipes and old code against `main`** (size M; needs 02-P3-1, 02-P4-3)
  - Build: for the 49 modules that v2.1.5 had: old exports and recipes into `main`; the public API of the 75 old projects against today's; permissions and features that disappeared.
  - Checks: each removal or stricter rule is in the changelog's "Breaking Changes", or a changelog line is proposed.
- **02-P5-12 Claims of the changelog: what breaks** (size L; needs 02-P5-4)
  - Build: a ledger with one row per bullet under "Breaking Changes" and each "Upgrade" note: proven by test, by rehearsal, by reading, or not proven. New tests where a user would lose something.
  - Checks: rows are made by script from the file, so none is left out; a random 20 are repeated by another agent with the same result in at least 19.
- **02-P5-13 Claims of the changelog: new modules** (size L; needs 02-P5-5 to 02-P5-10, 02-P5-16 to 02-P5-18)
  - Build: the same for "New Modules".
  - Checks: as 02-P5-12.
- **02-P5-14 Claims of the changelog: change logs** (size L; needs 02-P5-12)
  - Build: the same for "Change Logs". Split by area into pull requests of at most 150 rows.
  - Checks: as 02-P5-12.
- **02-P5-15 Verdict for `main`** (size S; needs 02-P3-6, 02-P5-3, 02-P5-11 to 02-P5-14)
  - Build: the page, from the inventory with every row filled.
  - Checks: A1; the maintainer can answer after reading it what was not proven.

### P6 Pull request #1319

Goal: each item of its list proven, and nothing else changed. Entry: 02-P0-4; 02-P6-6 also needs 02-P4-11. Exit: a full verdict for its head. If it merges before this phase is done, the rest runs on `main` against the commit before the merge, and the findings go to `main`.

- **02-P6-1 Proof runner** (size M; needs 02-P0-4)
  - Build: `Verification prove <manifest>` with the four kinds of 5.9, run in a session or in the private repository, never in a public workflow.
  - Checks: on three merged pull requests of history with a known repair, the proof passes; with a test that never fails, it says "not proven"; a test that fails for another reason than the item's is not accepted; the ten proofs of 02-P0-4 come out the same.
- **02-P6-2 Proofs: checkout, payments and orders** (size L; needs 02-P6-1)
  - Build: a proof for each item of the manifest in this area, including payment rate limits.
  - Checks: A8 for these items; a second agent repeats a random fifth. Limits are tried at one below, at and one above the limit.
- **02-P6-3 Proofs: AI, data and integrations** (size L; needs 02-P6-1)
  - Build and checks: as 02-P6-2 for these items.
- **02-P6-4 Proofs: platform, contact center, workforce and tenants** (size L; needs 02-P6-1)
  - Build and checks: as 02-P6-2 for these items.
- **02-P6-5 Proofs: guards, reuse, pages** (size M; needs 02-P6-1)
  - Build: one offending sample per guard; before and after for each page item.
  - Checks: each guard fails on its sample with a message that says what to do; the allowlists hold no entry that is not needed.
- **02-P6-6 Compare with `main`** (size M; needs 02-P4-11)
  - Build: all surfaces and scenarios; every difference sorted; questions to the author.
  - Checks: A9 for this pull request. Changes that an existing store or site must act on are in its upgrade notes.
- **02-P6-7 Upgrades** (size S; needs 02-P3-7)
  - Build: U2 and U6 on three databases; a store that does not turn on the new optional features, and one that does.
  - Checks: rules 1 to 7 of 5.5.3; the seven new steps ran with rows.
- **02-P6-8 Full verdict** (size S; needs 02-P6-2 to 02-P6-7)
  - Build: the page for the head that enters the queue.
  - Checks: A8, A9, A14, A15; the last run was complete, not partial.

### P7 The other two, and all together

Goal: the order of merging holds in practice. Entry: 02-P4-11. Exit: a verdict for #1706, for #1711 and for the combination.

- **02-P7-1 #1706: jobs** (size L; needs 02-P3-7, 02-P4-11)
  - Build: comparison; U4 and U8 with tasks turned off, rescheduled and running; each job run once with work to do and once without; two servers with a stop in the middle of a job. 148 tasks became jobs: split the runs with work to do by area.
  - Checks: rule 9 of 5.5.3; for each of the tasks that became a job, the same work was done by task and job from the same start; the number of stored runs per day on a site with every feature on is measured against the figure in its description.
- **02-P7-2 #1711: verdict** (size S; needs 02-P4-11)
  - Build: sorted differences, U1 on it, its files checked against the published standard by an agent that did not write it. If it merges earlier, this runs on `main`.
  - Checks: ACH output is byte for byte what it was.
- **02-P7-3 All together** (size M; needs 02-P6-8, 02-P7-1, 02-P8-5)
  - Build: comparison of the combination with the sum of the single ones; U5 and U9.
  - Checks: a difference that appears only in the combination is listed first; each has an owner.

### P8 Pull request #1558

Goal: the PSA platform does what its guide says, and existing modules change only as it says. Entry: 02-P0-5, 02-P4-11. Exit: a full verdict for its head. It should be based on #1319 and #1706 by then; if not, the page says so.

- **02-P8-1 Prove the open claims** (size L; needs 02-P0-5)
  - Build: a test for each row of the ledger of 02-P0-5 that has none, offered to the author as patches; a row that only a person can check says so.
  - Checks: no row is empty; a sample of 20 is repeated by another agent. The month-end lines that its golden fixture still expects differently are settled by the fixture's owner, not by a builder.
- **02-P8-2 Compare the existing modules** (size M; needs 02-P4-11)
  - Build: `main` against the branch with all PSA modules off: 57 modules are touched, 17 of them new, so 40 existing ones may differ.
  - Checks: A9 for these modules, on all surfaces of 5.4.1.
- **02-P8-3 Module check and orders for the 17 new modules** (size M; needs 02-P5-4)
  - Build: 5.6 on the branch; the PSA recipe on a new site and on a site that already uses tickets, agreements and invoicing.
  - Checks: A6 and A7 for its 37 new features, on three databases.
- **02-P8-4 One month of a service business, by someone else** (size L; needs 02-P4-7)
  - Build: scenario from the client's request to the paid invoice: estimate, signed proposal, agreement, project, time, approval, expenses, month end, invoice, payment, reports, portal. Expected amounts are worked out by hand from the documentation by an author who has not read the code. Journey: `Psa/MonthInAServiceBusiness`.
  - Checks: every amount, balance and report total equals the hand-made answer on three databases; run twice, nothing is billed twice; two people working at once give the same totals. Later on S3's company.
- **02-P8-5 Upgrades and full verdict** (size M; needs 02-P8-1 to 02-P8-4, 02-P3-7)
  - Build: U3 and U7; the page.
  - Checks: rules 1 to 8 of 5.5.3 with rows in Accounts, Approvals, Assets, Inventory, CRM, Tickets and Time Tracker before the upgrade; A9, A14.

### P9 Keep it

Goal: the same for each large change from now on. Entry: P6 done. Exit: the check has run on five further pull requests.

- **02-P9-1 When it runs, and what it costs** (size S; needs 02-P4-10)
  - Build: `verify` is set by itself for a pull request that changes more than 5,000 lines of `src`, a migration, a permission or a package version; advice in the pull request, then a required check when A12 holds and the maintainer agrees. The ceilings of 5.12 are replaced by measured ones.
  - Checks: documentation-only pull requests never start it; the paths agree with [`classify_changes.yml`](../../../.github/workflows/classify_changes.yml); the weekly report shows each lane under its ceiling or names the change.
- **02-P9-2 Runbook** (size S; needs 02-P6-8)
  - Build: `docs/engineering/verification/README.md` and a skill under `.agents/skills`: how to run, sort, repair noise, add a surface, read a page.
  - Checks: an agent with only the runbook makes a correct verdict for a small pull request.
- **02-P9-3 Score again** (size S; needs 02-P2-7, 02-P4-11)
  - Build: a score on the full set after P6 and after P8, with a quarter of the set replaced in between.
  - Checks: A10 and A11 on the set as replaced; the trend is on the results page.

## 7. Tests

### 7.1 What builders write

- Unit tests for each noise rule, reader, grouping and score, in `tests/CrestApps.OrchardCore.Testing.Comparison.Tests`, part of the ordinary unit lane.
- A sample module pair in the test projects, one version changed in known ways, as the open test of the comparison. It grows with each blind spot found.
- For each new check, a deliberate fault that makes it fail (named in the work items). A check without one is not merged.
- Journeys, UX checklists and screenshots for every screen test of P5 and P8, as `AGENTS.md` requires. This project adds no product screen.

### 7.2 What builders do not see

The planted defects, their witnesses and the controls (02-P2-5, 02-P2-7), including which repairs of history were taken back out; the 30 sealed scenarios and 10 sealed old sites (02-P2-8); the facts of one of the four old sites, whose seeder the sealed author writes and holds; and the names and inputs of failing sealed checks. A builder gets a description in words (5.8.1).

### 7.3 Who may do what

- **Builder of the tool:** writes P0, P1, P3, P4 and P5; never reads the private repository.
- **Sealed author:** writes packs, plants defects, judges "found"; builds none of P0, P1, P3 and P4, and not the code under test.
- **Prover and challenger:** write and attack the manifests, proofs and decisions for a pull request; neither wrote that pull request, and they are not the same session.
- **Maintainer:** decides the items of 5.4.5 and merges.

## 8. Risks and the hardest part

**The hardest part is noise.** Hundreds of pages with ids, times and generated markup, on two versions of a framework, can hide a handful of real differences. That is why the self-comparison comes before any use, why there is no list of ignored paths, and why grouping is measured by what a person has to read.

| Risk | Sign | Answer |
| --- | --- | --- |
| #1706 changes Orchard Core, so harmless changes in framework markup flood the comparison | One group with thousands of places | Compare first Orchard Core 19273 with 19276 on an empty branch, and keep those fingerprints as "framework" |
| The old site can't be built one day, because a package or container image disappears | The nightly job fails at restore | Keep the last good snapshot as a private artifact; packages stay on nuget.org, only previews move |
| Pull requests move faster than the verdict | "Commits behind" stays above zero | Impact map; ask for a pause of a day before the last run |
| Agents agree with each other and are both wrong | The person's sample finds errors | Different instructions for prover and challenger, a quote is required, the sample rule of 5.4.5 |
| A guard of one pull request rejects another | The nightly combination is red | Found early by 02-P0-6; the author of the later one adapts |
| Planted defects are too easy | Base line above 80% | Raise the share taken from history and from data and order defects |
| Too much runs | Costs above the ceilings | Rhythm changes, shown on the page |
| A sealed failure is described so well that the check is given away | Later scores jump in one area | The check counts as open and is replaced |
| A first verdict is read as a final one | "Ready" is said after P0 | The page can only say "not finished" or "not ready" until P6 or P8, and lists what is open |
| `libfaketime` behaves differently in a library | A suite hangs only there | Self-test first, a time limit per test, and the offset stated in every failure |

## 9. What needs a person

| What | Who | When it blocks | What goes on without it |
| --- | --- | --- | --- |
| A private repository for sealed checks | Maintainer | 02-P2-2 | P0, P1, P3, P4 and the public rules |
| An owner or app installation for it that builders' sessions do not have | Maintainer | 02-P2-5 | The runner with the example pack; scores marked "sealed by rule" |
| An author for the sealed sets who builds nothing here | Maintainer names the session or person | 02-P2-5, 02-P2-7, 02-P2-8 | The tool, without a score |
| The label `full-ci` on #1319 | Maintainer or the author | Part of 02-P0-4 | The rest of the first verdict; its Linux suites run on every push |
| Yes or no to comments, patches and pushes on others' pull requests | Maintainer | Handing over findings; default is comments with patches, no push | All analysis |
| Order of merging, and a pause of pushes before the last run | Maintainer and both authors | 02-P6-8, 02-P8-5 | Verdicts for pinned heads |
| The merge queue's 60 minute limit, or a split of the integration job (2.4) | Maintainer, or the author of #1558 | Merging #1558 | Everything else |
| Decisions on the items of 5.4.5 | Maintainer | Each verdict | Sorting by agents |
| Live checks: calls with a carrier, a card payment in a provider's test mode, a bank's acceptance of a file, the outside services #1558 connects to | People with the accounts | Never; listed as not checked | Stand-ins |
| A screen reader pass on public and payment pages | A person | Never; listed as not checked | Script checks |

## 10. Dependencies and shared work

- **S1 and S4 are built here.** Others may use 02-P1-1 (PostgreSQL), 02-P1-2 (existing data), 02-P1-4 (snapshots) and 02-P2-2 (runner) as soon as each merges. If 09 starts first and needs PostgreSQL, 09-P0-2 may build it, as [its plan](09-payment-and-permission-attack-tests.md) says; 02-P1-1 then closes.
- **S2** (project 09): fault points and seeds for 02-P3-6 and 02-P5-3 when they exist. **S3** (project 04): the reference company joins the scenarios of P4 and P8; until then the shipped sample recipes are used. Nothing here waits for either. S5 and S6 are not used.
- **Project 09** owns the access matrix, attack tests and money rules. This project runs its suites on both sides and gives it the permission differences.
- **Project 06** starts after #1558 merges, so it waits for 02-P8-5.
- **Projects 07, 08, 10, 11 and 12** hand their sealed material in as packs. Project 12's entry point (12-P0-13) is a pack command of 5.8.2.
- **Project 03** (publishing packages) is on hold. The verdict page is written so that it could be used there, and nothing more.
- **#1558** already runs one suite on SQL Server and keeps golden fixtures; its variable name and its fixtures are kept as they are.

## 11. Open questions

| # | Question | Recommendation | If nobody answers |
| --- | --- | --- | --- |
| Q1 | In which order do the pull requests merge? | #1711 any time, #1319, #1706, #1558 (5.10) | Work follows this order; the nightly combination uses it |
| Q2 | Does the upgrade also have to work from v2.0.0 and 2.1.0 to 2.1.4? | No: v2.1.5 first, then as the documented path | Only v2.1.5 is rehearsed, and the upgrade page says to go to 2.1.5 first |
| Q3 | May the check block a merge? | After 20 clean runs, for unexplained differences and failed upgrades only | It advises |
| Q4 | Must a site on today's `main` upgrade without loss? | Yes for the rehearsal, no promise in the docs | Rehearsed, reported, not promised |
| Q5 | Where do sorted decisions live while a pull request is open? | In the private repository, public after the merge | That way |
| Q6 | Should the new public API of all projects get baselines? | No: the comparison shows changes; baselines only for the packages others build on | 20 baselines stay, and those #1319 adds |
| Q7 | May findings in #1319 and #1558 be repaired by this project? | Tests yes, product code by the author | Patches are offered, not pushed |
| Q8 | Must a pull request wait for its full verdict? | #1319 and #1711 no, #1706 and #1558 for their upgrades (5.10) | The maintainer merges as today; this work follows on `main` |

## 12. Assumptions and what was not verified

- Run for this plan: the unit suite of `main` at two dates and a small .NET program under `libfaketime` (2.5). Not run: the integration, activation and browser suites on another date, the unit suite on any third date, anything on PostgreSQL or SQL Server, and a v2.1.5 site.
- That Orchard Core sites of this solution work on PostgreSQL as whole sites is assumed. Today's evidence is store-level only.
- That the source of `OrchardTestHost` compiles against Orchard Core 3.0 is a guess with a fallback (5.3).
- The failures of the renewal test on days other than 2026-12-28 are calculated, not observed.
- That every feature that can be on together starts in one tenant is not known; 02-P0-2 finds out, and falls back to feature sets.
- Feature counts come from the `Feature` attributes in `Manifest.cs` files, with one for a manifest that has none. The running site may count differently; 02-P0-10 settles it.
- Coverage in section 13 is by names in test files, not by what ran. A module that comes along as a dependency is not counted, so real coverage is somewhat higher; a module that is only mentioned is counted, so for single modules it can be lower.
- Conflict counts are for the heads named at the top and change with every push. The ceilings in 5.12, the sizes of the planted set and the 30 items per person are proposals.
- The number of runner-minutes counts the time of each job, not what GitHub bills. That standard runners cost a public repository nothing is what the comment in `build_and_test.yml` says; the private repository's cost is to be measured.
- Which SQL Server and PostgreSQL versions site owners use is not known. CI uses 2022 and 17.
- Whether a private repository can be kept from builders' sessions depends on how the maintainer's accounts and app installations are set up, which was not looked at.

## 13. Appendix: which modules a site test names

Script of 2026-12-28 on 159a3d2b: a module counts when a test file has its assembly name, or a constant that holds one of its feature ids. 173 entries: 172 modules and the CrestApps Theme. 64 are named by an integration suite, 52 by the activation suite, 35 by a browser suite.

| State | Modules |
| --- | --- |
| Named by a browser test (35) | AI, AI.A2A, AI.Chat, AI.Mcp, AI.Mcp.Resources.Ftp, AI.Mcp.Resources.Sftp, Accounts, Addresses, Agreements, Agreements.Invoicing, Attachments, Banking, BusinessDocuments, BusinessHours, Checkout, Checkout.BankDebits, ContactCenter, ContentTransfer, FollowUps, Invoicing, PaymentAuthorizations, Proposals, Reports, Resources, Signatures, Surveys, Telephony, TenantHierarchy, Theming, TimeTracker, Timeline, Transactions, Users, Waivers, CrestAppsTheme |
| Named by an integration, activation or distributed test only (66) | AI.Agent, AI.DataSources, AI.FileSources, AI.Memory.Elasticsearch, AI.WebCrawlers, Accounts.B2B, AgenticCommerce, Approvals, Assets, Asterisk, Calendars, Carts, Commerce, Commerce.StoreProfile, Commerce.Webhooks, ContentAccessControl, Customers, DncRegistry, EmailOutbox, Geo, Inventory, KnowledgeBase, Learning, Learning.AI, Learning.Assessments, Learning.Certifications, Learning.Classes, Learning.Commerce, Learning.Coursework, Learning.Credentials, Learning.Lti, Learning.Packages, Learning.Programs, Learning.Surveys, Learning.Xapi, MailingLists, Omnichannel, Omnichannel.Email, Omnichannel.Managements, Omnichannel.Messaging, Omnichannel.Messaging.Email, Omnichannel.Messaging.Sms, Omnichannel.Voice, Orders, Payroll, Products, Recipes, Scheduling, Seo, ServiceLevels, Shipping, SignalR, Skills, Staff, Stripe, Subscriptions, Surveys.AI, Taxation, Teams, Telephony.Azure, Telnyx, Tickets, WebSockets, Webhooks, WorkOrders, Workforce |
| Named by no site-level test, already in v2.1.5 (29) | AI.Chat.Claude, AI.Chat.Copilot, AI.Chat.Interactions, AI.DataSources.AzureAI, AI.DataSources.Elasticsearch, AI.DataSources.PostgreSQL, AI.Documents, AI.Documents.Azure, AI.Documents.AzureAI, AI.Documents.Elasticsearch, AI.Documents.OpenXml, AI.Documents.Pdf, AI.Memory, AI.Memory.AzureAI, AI.Prompting, AzureAIInference, ContentFields, ContentTransfer.OpenXml, DncRegistry.Azure, Ollama, Omnichannel.EventGrid, Omnichannel.Sms, OpenAI, OpenAI.Azure, PhoneNumbers, PhoneNumbers.Verifications, Reports.OpenXml, Roles, TimeZones |
| Named by no site-level test, new (43) | AI.FileSources.Ftp, AI.FileSources.Sftp, AI.WebMcp, Bookings, Cartesia, Checkout.MailingLists, Classifieds, Consent, ContentTransfer.Azure, DataConnectors, DataConnectors.SqlServer, Dispatch, Downloads, ElevenLabs, ExchangeRates, Fulfillment, Fundraising, Geo.AzureMaps, Geo.GoogleMaps, Geo.Osrm, MailingLists.Mailchimp, Marketing, Marketplace, Markets, Memberships, NLWeb, Omnichannel.Messaging.Azure, OrTools, Outreach, PayLater, Plaid, PointOfSale, Products.AzureAI, Products.Elasticsearch, Products.Lucene, ProtectedFiles.Azure, Receipts, Reports.Pdf, Reviews, SiteResources, Tickets.ContactCenter, Wizard, Workforce.ContactCenter |
| Named by no unit test (11) | AI.Documents.Azure, AI.Documents.Elasticsearch, AI.Memory.Elasticsearch, Commerce.StoreProfile, ContentTransfer.Azure, DncRegistry.Azure, EmailOutbox, Ollama, Omnichannel.Messaging.Azure, Telephony.Azure, CrestAppsTheme |
