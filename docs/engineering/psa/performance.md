# PSA load and soak results (WP16-T04)

The budgets of the PSA plan, section 23 (decision D-26), measured on one machine against SQLite. The budgets and the
reference data set are described in [budgets.md](budgets.md); this page holds the numbers WP16-T04 measured and says
how to measure the budgets that need SQL Server or a production-sized environment.

## How to run it

The load run is `ProfessionalServicesLoadTests` in `tests/CrestApps.OrchardCore.ProfessionalServices.IntegrationTests/Performance/`. It is heavy, so it
only runs when asked: without `PSA_LOAD_TESTS=true` every test is skipped, and CI and the normal test run stay fast. The
tests carry the trait `Category=Load`.

```powershell
dotnet build tests/CrestApps.OrchardCore.ProfessionalServices.IntegrationTests -c Release
$env:PSA_LOAD_TESTS = 'true'
$env:PSA_LOAD_SCALE = '0.01'   # the share of the reference data set; 0.01 when not set
dotnet tests/CrestApps.OrchardCore.ProfessionalServices.IntegrationTests/bin/Release/net11.0/CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.dll -trait "Category=Load" -showLiveOutput
```

What it does:

1. Sets up a tenant from the `ProfessionalServices` recipe (with Agreement Billing, Time Approvals and Dispatch) in the integration
   host, on SQLite.
2. Fills it with a scaled copy of the reference data set from `ProfessionalServicesReferenceDataGenerator` (the generator the benchmarks
   use, linked into the project): the accounts as `Account` content items, each with an active agreement and an hours
   entitlement; the tickets as `Incident` content items with their desk, status, priority, account and creation date; the
   time entries in the Time Tracker store. The tenant is filled once per run and shared by the tests.
3. Times each budget and writes p50, p95 and the maximum to the test output, with the budget and whether the p95 is
   within it. A test fails when a p95 is over its budget.

Pages are requested over HTTP with a signed-in administrator's cookie, after two warm-up requests that compile the views
and fill the caches; 20 timed requests each. Services are timed inside a tenant scope.

## Results

Measured on 14 December 2026, on a developer workstation (Windows 11, .NET 11.0.1, SQLite in the integration host), at
scale 0.01: 20 accounts, 5,000 tickets, 20,000 time entries. Times are p95 unless the row says otherwise.

| Budget (plan section 23) | Budget (p95) | Measured (p95) | Within | Test |
| --- | ---: | ---: | --- | --- |
| Admin list page: tickets | 800 ms | 60 ms (p50 19 ms) | Yes | `AdminPages_WithinTheirBudget` |
| Admin list page: tickets, second page | 800 ms | 17 ms | Yes | same |
| Admin list page: accounts | 800 ms | 20 ms | Yes | same |
| Admin list page: agreements | 800 ms | 18 ms | Yes | same |
| Admin list page: invoices | 800 ms | 21 ms | Yes | same |
| Admin list page: projects | 800 ms | 12 ms | Yes | same |
| Admin list page: time approvals | 800 ms | 13 ms | Yes | same |
| Billing review | 800 ms | 16 ms | Yes | same |
| Allocation board | 800 ms | 13 ms | Yes | same |
| Admin dashboard (KPI widgets) | 800 ms | 18 ms | Yes | same |
| Ticket page | 600 ms | 20 ms | Yes | same |
| Resource planning board (the page) | 1.5 s | 15 ms | Yes | same; the 200 people × 12 weeks budget is WP10's test |
| Dispatch board | 1.5 s | 17 ms | Yes | same; the reference set has no visits, so this is the empty board |
| Coverage resolution | 20 ms | 0.1 ms (195 resolutions) | Yes | `CoverageResolution_WithinTwentyMilliseconds` |
| Approving a 60-entry period | 3 s | 0.2 s (submitting it: 0.14 s) | Yes | `ApprovingASixtyEntryPeriod_WithinThreeSeconds` |
| Posting 10,000 billable items | under 10 min | 3.3 min (196 s); 6.1 min (366 s) in an earlier run | Yes | `PostingTenThousandBillableItems_WithinTenMinutes` |
| Recalculating a 2,000-task project | 2 s | 135 ms on SQLite (WP09) | Yes | `ProjectsWorkflowTests.Recalculate_2000Tasks_OnTheDatabase` |
| Resource board, 200 people × 12 weeks | 1.5 s | See the WP10 report | Yes | `ResourcePlanningBoardTests.Board_200PeopleTwelveWeeks_WithinBudget` |

The plan sets no budget of its own for these. They are compared with the admin list budget, because
an administrator opens the KPI report like a list, and are reported rather than asserted:

| Measurement | Compared with | Measured | Test |
| --- | ---: | --- | --- |
| Data sets the KPIs read, every row of each | 800 ms | Tickets 206 ms p95 (5,000 rows); time entries 425 ms p50, 1.1 s p95 over 3 reads (20,060 rows); the others under 16 ms | `DataSets_Measured` |
| PSA KPIs report | 800 ms | 0.80–0.93 s p50, 0.96–1.38 s p95 over 5 runs: **over** | `KpiReports_Measured` |
| PSA financial KPIs report | 800 ms | 0.94–1.07 s p50, 1.27–2.09 s p95: **over**; 3.9 s p95 in the first run, read after the 10,000 posted items | same |

## Hotspot fixed

- **The KPIs read the time entries twice.** `ProfessionalServicesKpiDataLoader` read the Time Approval `TimeEntries` data set once for the
  entries and again to find each person's work role, so the largest data set was read twice on every KPI page and every
  nightly snapshot. It now reads it once and derives the work roles from the same rows.
  `ProfessionalServicesKpiDataLoaderTests.LoadAsync_ReadsEachDataSetOnce` (unit tests) counts the reads of each data set; the old code read
  `TimeEntries` twice. It saves one read of the time entries per KPI page (about 0.4 s at scale 0.01), but the run-to-run
  noise of the report timings over 5 runs is as large, and the reports stay over the list budget: see the follow-up
  below.

## Not measured here, and how to measure them

These need SQL Server or a production-sized environment; SQLite on one workstation can't answer them.

| What | Why not here | How to measure |
| --- | --- | --- |
| Every budget at the full reference size (500,000 tickets, 2,000,000 time entries) | Filling SQLite with the full set takes hours and SQLite is not the production database | Run the load tests with `PSA_LOAD_SCALE=1` against a tenant on SQL Server (set the integration host's connection string, as the SQL Server job of `build_and_test.yml` does), on hardware like production's database tier. The tests and the generator are the same; only the scale and the database change |
| Pages under concurrent users (soak) | One process, one client | Point a load tool (k6, JMeter or Azure Load Testing) at a staging tenant filled with `PSA_LOAD_SCALE=1`, with 50 staff signed in, for at least an hour; watch p95 per route, the database's DTU or CPU, and memory for growth |
| Posting 10,000 items on SQL Server | SQLite's single writer and local disk differ from SQL Server's round trips | Run `PostingTenThousandBillableItems_WithinTenMinutes` against SQL Server; the posting reads and updates each item one by one (see the risk below), so round-trip latency matters |
| KPI reports at the full size | The KPI loader reads whole data sets into memory, up to `ProfessionalServicesAnalyticsConstants.MaxRows` (200,000) rows each; at the reference size the time entries and tickets pass that cap | Run `KpiReports_Measured` at scale 1 on SQL Server. Expect it to be over budget and the KPIs to be computed from truncated data (the loader logs a warning); see the follow-up below |
| Background jobs side by side with users (recurring billing, SLA timers, KPI snapshots) | Needs the soak environment | Part of the soak run above, with the background tasks on their production schedule |

## Risks and follow-ups

- **KPIs at the reference size.** The KPI loader reads every row of the tickets and time entries the user may see and
  joins them in memory. At 1% this already takes about a second, over the list budget; it grows linearly, and above 200,000 rows a data set is
  cut off, so the KPIs would be computed from part of the data. The KPIs need to be computed from aggregates (grouped
  queries per period, or the nightly snapshots extended to cover the report) before a tenant reaches that size. A first
  step that needs no new design: pass the approval state and the period to the data sets as filters, so the database
  returns only the approved entries of the period instead of every entry.
- **Posting is per item.** Posting 10,000 items took 3.3 to 6.1 of the 10 minutes on SQLite: 20 to 36 ms an item, mostly
  because each item is read again by id (`ChargesBillableSource.MarkBilledAsync`) and saved one by one with its two
  indexes. Batching the lookups (the posting already holds the items) would cut most of it; until then, a slower
  database could take it over the budget.
- **Tickets list at 500,000 tickets.** The list was fast at 5,000 tickets, but its count query and the filters that are
  not on an index column grow with the table; measure it at scale 1 on SQL Server before a large tenant goes live.
