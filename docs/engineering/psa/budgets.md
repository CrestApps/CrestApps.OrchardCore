# PSA performance budgets and reference data set

Copied from the PSA plan, section 23 (decision D-26). The budgets are targets checked by benchmarks on the reference data
set. The work package that builds the code adds the benchmark that proves a budget and fills in its row of the
*Benchmark* column in the same pull request; WP16-T04 (load and soak) runs them all again.

## Reference data set

| Records | Count | Notes |
| --- | ---: | --- |
| Staff | 50 | |
| Accounts | 2,000 | Low-index accounts own more tickets and projects (large customers) |
| Tickets | 500,000 | Spread over the two years before the anchor, numbered in creation order |
| Time entries | 2,000,000 | Four in five on tickets, the rest on project tasks |
| Projects | 300 | The first project holds 2,000 tasks (the recalculation budget) |
| Project tasks | 100,000 | Finish-to-start predecessors on earlier tasks of the same project |

The data set comes from `ProfessionalServicesReferenceDataGenerator` in
`tests/CrestApps.OrchardCore.Benchmarks/ProfessionalServices/ReferenceData/`:

- It is deterministic: the same size and seed (default `20261116`) give the same records on every machine and .NET
  version, with stable, readable IDs (`staff-0001`, `acc-00001`, `tkt-0000001`, `te-00000001`, `prj-0001`,
  `task-0000001`). Times fall in the two years before the anchor, Monday 16 November 2026, noon in New York (the PSA unit
  tests' fixed clock).
- It streams records (`Tickets()`, `TimeEntries()`, ...) or returns one by index (`GetTicket(i)`), so a benchmark never
  has to hold 2,000,000 entries in memory.
- It scales: `ProfessionalServicesReferenceDataGenerator.Create(0.01)` is the 1% smoke data set (1 staff member, 20 accounts, 5,000
  tickets, 20,000 time entries, 3 projects, 1,000 tasks); `ProfessionalServicesReferenceDataSize.Reference with { Staff = 200 }` changes
  one count (the resource board budget needs 200 people).
- Its records (`GeneratedStaff`, `GeneratedAccount`, `GeneratedTicket`, `GeneratedTimeEntry`, `GeneratedProject`,
  `GeneratedProjectTask`) are plain records; each benchmark maps them onto the real records of the modules it measures.
  Lookup values (work roles, stages, desks, statuses) are the short IDs in `ProfessionalServicesReferenceVocabulary`.

Print the counts and the generation time:

```
dotnet run -c Release --project tests/CrestApps.OrchardCore.Benchmarks -- professional-services-data 0.01
dotnet run -c Release --project tests/CrestApps.OrchardCore.Benchmarks -- professional-services-data 1
```

`tests/CrestApps.OrchardCore.Tests/ProfessionalServices/ProfessionalServicesReferenceDataGeneratorTests.cs` checks that the generator is deterministic,
scales, and that every reference points at a record of the same data set.

## Budgets (p95, on the reference data set)

| Operation | Budget (p95) | Built in | Benchmark (filled by the work package that proves it) |
| --- | ---: | --- | --- |
| Admin list page | 800 ms | Every work package with a list | WP16-T04: `ProfessionalServicesLoadTests.AdminPages_WithinTheirBudget` (opt-in load run; numbers in [performance.md](performance.md)) |
| Ticket page | 600 ms | WP04 | WP16-T04: `ProfessionalServicesLoadTests.AdminPages_WithinTheirBudget` (the ticket page) |
| Coverage resolution | 20 ms | WP06-T05 | WP16-T04: `ProfessionalServicesLoadTests.CoverageResolution_WithinTwentyMilliseconds` |
| Approving a 60-entry period | 3 s | WP08-T02, T04 | WP16-T04: `ProfessionalServicesLoadTests.ApprovingASixtyEntryPeriod_WithinThreeSeconds` |
| Recalculating a 2,000-task project | 2 s | WP09-T02 | WP09: `ProjectSchedulerBenchmarks` (the pure schedule of the 2,000-task reference project); `ProjectSchedulerGoldenTests.LargeNetwork_ScheduledWithinTheRecalculationBudget` (golden 2,000-task network); `ProjectsWorkflowTests.Recalculate_2000Tasks_OnTheDatabase` in the PSA integration tests (read, schedule and save). Measured locally (2026-12-12): pure schedule about 25 ms; on SQLite 135 ms with all 2,000 tasks written, 38 ms after a slip |
| Resource board for 200 people × 12 weeks | 1.5 s | WP10-T04 | WP10: `ResourcePlanningBoardTests.Board_200PeopleTwelveWeeks_WithinBudget` (the board service on SQLite: 200 staff with two allocations each, published shifts, time off, holidays and calendar absences read through their sources, 12 weekly columns); `ResourceBoardBenchmarks` (the capacity calculator and board rows for 200 people over 84 days). Measured locally (2026-12-12): see the WP10 report |
| Posting 10,000 billable items in a background job | under 10 minutes | WP13-T03 | WP16-T04: `ProfessionalServicesLoadTests.PostingTenThousandBillableItems_WithinTenMinutes` |
