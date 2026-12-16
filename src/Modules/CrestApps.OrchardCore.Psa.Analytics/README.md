# PSA Analytics

The cross-module KPIs of the PSA (plan section 19), computed by joining the data sets the blocks publish:
utilization, service level attainment, response and resolution times, backlog aging, first contact resolution, CSAT,
reopen rate, billable realization, effective hourly rate, agreement profitability, entitlement consumption, MRR, ARR
and churn, project earned value and EAC, unbilled work, DSO and receivables aging, time approval compliance and change
success rate.

| Feature | ID |
| --- | --- |
| PSA Analytics | `CrestApps.OrchardCore.Psa.Analytics` |

## How it works

- `PsaKpiDataLoader` reads each block's data set through Orchard Core's `IDataSourceManager` **as the viewer**, so
  every data set applies its own scope, and joins them by ID into `PsaKpiData`. Configuration no data set publishes
  (Time Tracker stages and categories, rates) comes from the owning block's Abstractions services. Money is converted
  to one reporting currency (the Exchange Rates base currency); payments are dated by `Invoicing.InvoicePayments`;
  unbilled work counts approved items only; capacity is read for the period's days. A data set that can't be read,
  is cut off at 200,000 rows or has amounts with no exchange rate is recorded in `PsaKpiData.Issues`, and the reports
  start with an **Incomplete Data** table.
- `PsaKpiCalculator` is a pure engine over `PsaKpiData`; agreement profitability is the Agreements block's
  `AgreementProfitabilityCalculator`. Its test is the golden fixture `tests/fixtures/psa/analytics/kpis.json`
  (`PsaKpiGoldenTests`); `PsaKpiLoaderTests` (PSA integration tests) runs the real loader on stored records.
- The reports `psa-kpis` (`ViewPsaAnalytics`) and `psa-financial-kpis` (`ViewPsaFinancials`), under **Reports** →
  **Executive**, show the KPIs, link each figure to its list, and chart the snapshots. People show by display name
  and agreements by number and name. A KPI with nothing to measure, such as a rate over no records, has no
  value (so its card says **No data**) and no hint; a table cell shows `-`.
- `PsaKpiSnapshotBackgroundTask` keeps one snapshot a day, computed as the site's super user, measured through
  `BackgroundTaskTelemetry`. The data sets `PsaAnalytics.KpiSnapshots` and `PsaAnalytics.FinancialKpiSnapshots`
  publish them; money is only in the second, behind `ViewPsaFinancials`.
- The **PSA KPI Snapshot Taken** workflow event starts when a snapshot is kept.

Snapshots are derived data: there is no recipe or deployment step for them.

See the [technical documentation](../../CrestApps.Docs/docs/modules/psa-analytics.md) and the
[user manual](../../CrestApps.Docs/docs/user-manual/service-desk/psa-kpis.md).
