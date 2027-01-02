# Professional Services Analytics

The cross-module KPIs of professional services, computed by joining the data sets the blocks publish:
utilization, service level attainment, response and resolution times, backlog aging, first contact resolution, CSAT,
reopen rate, billable realization, effective hourly rate, agreement profitability, entitlement consumption, MRR, ARR
and churn, project earned value and EAC, unbilled work, DSO and receivables aging, time approval compliance and change
success rate.

| Feature | ID |
| --- | --- |
| Professional Services Analytics | `CrestApps.OrchardCore.ProfessionalServices.Analytics` |

## How it works

- `ProfessionalServicesKpiDataLoader` reads each block's data set through Orchard Core's `IDataSourceManager` **as the viewer**, so
  every data set applies its own scope, and joins them by ID into `ProfessionalServicesKpiData`. What a block computes itself is read
  from it: met and breached targets (`ServiceLevels.ServiceLevelTimers`), entitlement balances
  (`Agreements.AgreementBalances`), a project's actual cost and forecast (`Projects.ProjectBudgets`) and an agreement's
  profitability (`AgreementProfitabilityService`, with `ViewAgreementFinancials`). The last two are loaded only for what
  shows them (`KpiLoadOptions`), as they are computed one by one. Configuration no data set publishes
  (Time Tracker stages and categories, rates) comes from the owning block's Abstractions services. Money is converted
  to one reporting currency (the Exchange Rates base currency); payments are dated by `Invoicing.InvoicePayments`;
  unbilled work counts approved items only; capacity is read for the period's days. A data set that can't be read,
  is cut off at 200,000 rows or has amounts with no exchange rate is recorded in `ProfessionalServicesKpiData.Issues`, and the reports
  start with an **Incomplete Data** table.
- `ProfessionalServicesKpiCalculator` is a pure engine over `ProfessionalServicesKpiData`. Its test is the golden fixture `tests/fixtures/psa/analytics/kpis.json`
  (`ProfessionalServicesKpiGoldenTests`); `ProfessionalServicesKpiLoaderTests` (professional services integration tests) runs the real loader on stored records.
- The reports `professional-services-kpis` (`ViewProfessionalServicesAnalytics`) and `professional-services-financial-kpis` (`ViewProfessionalServicesFinancials`), under **Reports** →
  **Executive**, show the KPIs, link each figure to its list, and chart the snapshots. People show by display name
  and agreements by number and name. A KPI with nothing to measure, such as a rate over no records, has no
  value (so its card says **No data**) and no hint; a table cell shows `-`.
- `ProfessionalServicesKpiSnapshotBackgroundTask` keeps one snapshot a day, computed as the site's super user, measured through
  `BackgroundTaskTelemetry`. The data sets `ProfessionalServicesAnalytics.KpiSnapshots` and `ProfessionalServicesAnalytics.FinancialKpiSnapshots`
  publish them; money is only in the second, behind `ViewProfessionalServicesFinancials`. A snapshot counts the whole site, so both data
  sets and the reports' trend charts also need `ViewSiteWideProfessionalServicesTrends`.
- The **Professional Services KPI Snapshot Taken** workflow event starts when a snapshot is kept.
- **Insight cards**: `ProfessionalServicesInsightBackgroundTask` (02:45) loads `ProfessionalServicesKpiData` once as the super user and runs
  `ProfessionalServicesInsightDetector`, a pure engine with no AI, then `ProfessionalServicesInsightService.KeepAsync` keeps one `ProfessionalServicesInsight` per kind and
  record (collection `ProfessionalServicesAnalytics`, `InsightIndex`). A **ticket volume** card compares the tickets created in the
  latest window (7 days) on the site, each desk and each account with the mean and standard deviation of the 8 windows
  before it: a spike has at least 10 tickets, more than 2 standard deviations and at least 50% over the mean. An
  **at-risk agreement** card lists every reason that holds for an active agreement: an entitlement used faster than
  its period passes, its end within 60 days with no renewal, a loss or a margin under 20% over 90 days
  (`AgreementProfitabilityService`), 3 or more of its account's tickets that breached a target in 30 days, and
  a spike on its account. The thresholds are `ProfessionalServicesInsightSettings` (**Settings** → **Professional services analytics**,
  `ManageProfessionalServicesAnalyticsSettings`, the `Settings` recipe step). A card keeps the fingerprint of its reason codes and
  severity: a dismissed or handled card stays so while the fingerprint is the same and opens again when it changes; a
  card whose signal is gone is cleared, and deleted 180 days later.
- `ProfessionalServicesInsightAccess` filters the cards for the viewer when they are shown: `ViewProfessionalServicesAnalytics` to see any; financial
  reasons need `ViewProfessionalServicesFinancials`; a reason built on tickets shows only if the viewer's read of the Tickets data set
  sees as many tickets in its range, and an agreement card only if the viewer's read of the agreement register has the
  agreement. The accepted explanation shows only to people who see every reason.
- **Reports** → **Professional services insights** (`Admin/professional-services/insights`) lists the cards with `<admin-list>`, with **Mark handled**,
  **Dismiss** and **Open again** for a person with `ManageProfessionalServicesInsights` who sees every reason of the card
  (`ProfessionalServicesInsightAccess.CanManageAsync`); the **Professional Services Insights** dashboard widget (Admin Dashboard on) shows the most severe open
  ones. The Professional Services recipe adds it to the dashboard.
- With AI Suggestions on, the **Explain this insight** kind (`ProfessionalServicesInsightExplanation`, prompt
  `professional-services-insight-explanation`) drafts an explanation and next step for a person who may change the card; accepting it
  puts it on the card. With AI Agent on too, the `suggestProfessionalServicesInsightExplanation` tool joins the AI Suggestions Agent. With no
  AI model, the cards show their reasons and no AI button.

Snapshots and insight cards are derived data: there is no recipe or deployment step for them.

See the [technical documentation](../../CrestApps.Docs/docs/modules/professional-services-analytics.md) and the
[user manual](../../CrestApps.Docs/docs/user-manual/service-desk/professional-services-kpis.md).
