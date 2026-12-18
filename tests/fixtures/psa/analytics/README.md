# Analytics fixtures (`analytics/`)

Written by an independent fixture agent, 2026-12-03/04, for WP15-T00 (plan section 19 KPI table, M04 account health, M09, M11, M13, M23, plan section 20; guide section 4.2 and WP15-T03/T04). The agents that implement Psa.Analytics and the AI use cases do not edit these files; if a case looks wrong they stop and ask.

| File | Cases | Used by |
| --- | --- | --- |
| `kpis.json` | 21 | Psa.Analytics golden test (WP15-T03) |
| `insights.json` | 8 expected cards | Insight cards detection (M23, `PsaInsightDetectorTests`) |
| `ai-evaluation/*.json` | 8 files, 97 cases | AI use-case evaluation sets (WP15-T04); see [`ai-evaluation/README.md`](ai-evaluation/README.md) |

## `kpis.json`

### How the expected values were obtained

Every KPI value was computed by hand from the data set and typed into the generator, `build_kpis.py` (Python 3.12.2, standard library: `decimal` with 50-digit precision and `ROUND_HALF_UP`, which rounds halves away from zero; `zoneinfo` for local dates). The generator holds the data set and an independent function per KPI written from the formulas below; it recomputes every case and refuses to write the file on any disagreement. No CrestApps code was run. The tool lives in the fixture author's scratchpad (`fixture-tools/analytics/build_kpis.py`), outside the repository.

The case `utilization` is the guide's worked example, copied verbatim; the data set is built so that its December totals are exactly the worked example's numbers (`utilization-per-staff` proves it).

### File shape

Besides `schemaVersion`, `description` and `cases`, the file has `dataSets`, an object with one data set, `dec-2026`. Every case except `utilization` has `input = {dataSet, kpi, period, asOf, ...parameters}`:

| Field | Meaning |
| --- | --- |
| `dataSet` | Key in `dataSets` (always `dec-2026`). The test loads it into a fixture tenant (or into the KPI's input data sets) through the owning blocks. |
| `kpi` | Name of the KPI under test. |
| `period` | `{start, end}`: pure dates, both inclusive (the convention's "exclusive of the day after the last"), here December 2026. |
| `asOf` | Pure date: the KPI is evaluated at the end of this day (local). |
| `agreement`, `project`, `weights` | Parameters of the KPIs that need them. |

### The data set `dec-2026` (time zone `America/New_York`, currency USD)

| Section | Fields |
| --- | --- |
| `staff[]` | `id`, `workRole`, `costRate` (money per hour), `capacityMinutes` (December capacity from Resource Planning). |
| `stages[]` | `id`, `billable` (Billable category), `countsTowardUtilization`. |
| `standardRates` | Standard bill rate per hour by work role (the default rate card). |
| `timeEntries[]` | Approved entries: `id`, `staff`, `date` (local), `stage`, `minutes`, `chargedTo` (agreement or `null`), `project?`, `account`. All are approved; none are work-order time. |
| `timeApprovals[]` | Expected time approvals: `staff`, `periodStart`, `periodEnd`, `dueDate`, `submittedDate` (`null` = not submitted). |
| `tickets[]` | `id`, `account`, `priority`, `createdUtc`, `firstSolvedUtc` (`null` = never solved), `reopenCount`, `agentRepliesBeforeFirstSolve` (public agent replies before the first solve), `statusAtAsOf` (`Open`, `Solved`, `Closed` at the end of 31 December), `surveySent`, `rating` (1–5 or `null` = no response), `timers[]` `{metric, targetSeconds, elapsedSeconds (business hours), completedUtc (null = running)}`. |
| `agreements[]` | `id`, `account`, `kind`, `start`, `cancelledOn` (first day no longer active, or `null`), `recurring` `{amount, frequency: Month, Quarter, Year}` or `null`, `entitlement` (`{kind: Hours, minutesPerMonth}`, `{kind: Unlimited}` or `null`). |
| `invoices[]` | `id`, `account`, `issueDate`, `dueDate`, `lines[]` `{source, agreement, project, amount}`, `payments[]` `{date, amount}`. |
| `billableItems[]` | `id`, `source`, `account`, `amount`, `approvedDate`, `invoice` (`null` = not posted to an invoice). |
| `expenses[]`, `parts[]` | Costs: `id`, `date`, `agreement`, `project` (expenses), `amount`/`cost`. |
| `projects[]` | `id`, `account`, `billingMethod`, `start`, `contractValue`, `budgetCost` (BAC), `percentCompleteAsOf` (effort-based percent complete at `asOf`), `baselinePlannedPercentAsOf` (percent complete the baseline planned for `asOf`). |
| `changes[]` | `id`, `implementedOn` (local date the change reached Implemented or BackedOut; `null` = never), `backedOut`, `status?`. |
| `workOrders[]` | `id`, `completedDate` (`null` = open), `visits[]` `{date, status: Completed, Incomplete, Cancelled}`. |
| `accountHealthSignals[]` | `account`, `signals` (0–100 per signal kind present: `tickets`, `satisfaction`, `receivables`, `entitlement`, `renewal`). The signals are the providers' outputs (M04 D1); this fixture tests only their combination. |

### Formulas and rounding

General rules (numbered for reference by the implementer):

1. **Percentages** are `100 × numerator ÷ denominator`, rounded to 2 places, midpoint away from zero, written as decimal strings (`"56.25"`). A zero denominator gives `null`.
2. **Money** is computed exactly and rounded once at the end to 2 places, midpoint away from zero. Ratios that are not money or percentages (CPI, SPI, DSO, average rating) are rounded the same way to 2 places.
3. **Median and percentiles** use the nearest-rank method: sort ascending, take the value at 1-based rank `ceil(p × N ÷ 100)`. The median is p = 50, so for an even N it is the lower of the two middle values. The result is always a value of the set (integer seconds).
4. **Membership in the period** uses the local date (`America/New_York`) of an instant: t12's resolution at `2026-12-01T03:00:00Z` is 30 November locally and is outside December.
5. **Ages** are whole days: `asOf − date`.

| KPI (case) | Formula |
| --- | --- |
| Utilization % (`utilization`, `utilization-per-staff`) | Approved minutes in stages that count toward utilization ÷ capacity minutes, per person and in total. |
| SLA attainment % (`sla-attainment`) | Per metric and priority: timers completed in the period with `elapsedSeconds ≤ targetSeconds` (equal is met) ÷ timers completed in the period. Running timers are excluded. |
| First response / resolution time (`response-resolution-times`) | Median and p90 (rule 3) of `elapsedSeconds` of the timers of that metric completed in the period, all priorities. Output in seconds, as the plan defines the KPI (not minutes). |
| Backlog aging (`backlog-aging`) | Tickets with `statusAtAsOf = Open` (reopened tickets included), by age since the local creation date: 0–1, 2–7, 8–30, 31+ days. |
| First-contact resolution % (`first-contact-resolution`) | Among tickets first solved in the period: `agentRepliesBeforeFirstSolve = 1` and `reopenCount = 0`, ÷ tickets first solved in the period. |
| CSAT (`csat`) | Over tickets first solved in the period with `surveySent`: average of the ratings given (2 places) and responses ÷ surveys sent. |
| Reopen rate % (`reopen-rate`) | Tickets first solved in the period with `reopenCount ≥ 1` ÷ tickets first solved in the period. |
| Billable realization % (`billable-realization`) | Σ invoice-line amounts (invoices issued from the period start to `asOf`) whose source is one of the period's billable-stage entries ÷ Σ over those entries of `minutes ÷ 60 × standard rate of the person's work role`. Covered and uninvoiced time count in the denominator only; write-downs (m3 billed 900.00 of 1050.00) lower it. |
| Effective hourly rate (`effective-hourly-rate`) | Per agreement: Σ amounts of lines with that `agreement` on invoices issued in the period ÷ hours of approved time charged to it in the period (any stage). `null` when no time. |
| Agreement profitability (`agreement-profitability`) | Per agreement: that revenue − (Σ minutes ÷ 60 × the person's cost rate for time charged to it + expenses + parts dated in the period). Margin % = profit ÷ revenue, `null` without revenue. |
| Entitlement consumption (`entitlement-consumption`) | Used = billable-stage minutes charged to the agreement from the period start to `asOf`; consumption % = used ÷ granted. Forecast: daily burn = used ÷ elapsed days (period start to `asOf`, inclusive); exhaustion date = `asOf + ceil((granted − used) ÷ burn)` days; `null` when nothing is used. |
| MRR / ARR / churn (`mrr-arr-churn`) | MRR on a day = Σ recurring amounts of agreements active that day (`start ≤ day < cancelledOn`), normalized to a month (quarter ÷ 3, year ÷ 12). Start = MRR on the period's first day; end = MRR on its last day; ARR = end MRR × 12; new MRR = agreements starting after the first day and on or before the last; churned MRR = agreements active on the first day with `cancelledOn` in the period; churn % = churned ÷ start MRR. (Start + new − churned = end.) |
| Project margin and EAC (`project-margin-eac`) | AC = time at cost + expenses up to `asOf`; EV = BAC × percent complete; PV = BAC × baseline planned percent; CPI = EV ÷ AC; SPI = EV ÷ PV; EAC = BAC ÷ CPI using the **unrounded** CPI; ETC = EAC − AC; VAC = BAC − EAC; forecast margin = contract value − EAC (and % of contract value); billed to date = project invoice lines issued up to `asOf`; margin to date = billed − AC. |
| Unbilled WIP (`unbilled-wip`) | Billable items approved on or before `asOf` and not on an invoice, by age since approval: 0–30, 31–60, 61–90, 91+ days (count and amount). |
| DSO and AR aging (`dso`) | Receivables = Σ open balances (lines − payments dated up to `asOf`) of invoices issued up to `asOf`; credit sales = Σ invoices issued in the period; DSO = receivables ÷ credit sales × days in the period. AR aging by days past the due date: current (not yet due), 1–30, 31–60, 61–90, 91+. |
| Time approval compliance (`time-approval-compliance`) | Expected = approvals whose period ends in the reporting period; on time = submitted on or before the due date; % = on time ÷ expected. |
| Change success rate (`change-success-rate`) | Changes with `implementedOn` in the period and not backed out ÷ changes with `implementedOn` in the period (rejected and scheduled changes are excluded). |
| First-time fix rate (`first-time-fix-rate`) | Work orders completed in the period with exactly one visit that is not `Cancelled` ÷ work orders completed in the period. |
| Account health score (`account-health-*`) | Σ (weight × signal) ÷ Σ weight over the signals present for the account (absent signals and their weights are left out); `null` with no signal; 2 places. |

### Interpretations

1. Ticket KPIs about solving (FCR, CSAT, reopen rate) use the set of tickets whose **first** solve falls in the period; a reopened ticket stays in that set and counts as reopened.
2. Agreement revenue is what was invoiced in the period (recurring additions, overage, time); nothing is prorated or deferred (revenue recognition is out of scope, M18). An annual addition invoiced in another month (agr-cora) gives no December revenue.
3. "Hours worked under an agreement" (effective hourly rate) counts all approved time charged to it, billable or not.
4. Signal values for account health come from the providers; their own formulas are tested by their modules, not here.

### Case index

| ID | KPI |
| --- | --- |
| `utilization` | Utilization % (worked example, inline input) |
| `utilization-per-staff` | Utilization % per person and total |
| `sla-attainment` | SLA attainment % per metric and priority |
| `response-resolution-times` | Median and p90 first response and resolution |
| `backlog-aging` | Backlog aging buckets |
| `first-contact-resolution` | First-contact resolution % |
| `csat` | CSAT average and response rate |
| `reopen-rate` | Reopen rate % |
| `billable-realization` | Billable realization % |
| `effective-hourly-rate` | Effective hourly rate per agreement |
| `agreement-profitability` | Agreement profitability |
| `entitlement-consumption` | Entitlement consumption and forecast exhaustion date |
| `mrr-arr-churn` | MRR, ARR and churn |
| `project-margin-eac` | Project margin, EAC, CPI, SPI |
| `unbilled-wip` | Unbilled WIP by age |
| `dso` | DSO and AR aging |
| `time-approval-compliance` | Time approval compliance |
| `change-success-rate` | Change success rate |
| `first-time-fix-rate` | First-time fix rate |
| `account-health-default-weights` | Account health score, equal weights |
| `account-health-custom-weights` | Account health score, custom weights |

## `insights.json`

Written with the insight cards (M23) by the agent that built them, not by the independent fixture agent: the records are
built so that each signal holds for exactly one agreement, and every expected figure was worked out by hand from the
detection rules in the Psa.Analytics README, with the default thresholds the file repeats in `settings`.

| Section | Fields |
| --- | --- |
| `asOf`, `timeZone`, `currency` | The last day the detection looks at (31 December 2026), `America/New_York`, USD. |
| `ticketBatches[]` | `account`, `desk`, `deskName`, `day` (UTC date; each ticket is created at 15:00 UTC), `count`, `breached` (how many of the batch missed a service level target). Nine weekly windows: 2 tickets a week then 12 on `acct-spike`, 3 a week on `acct-normal`, 30 a week on `acct-steady`, and 5 tickets (4 breached) on `acct-sla` on 10 December. |
| `agreements[]` | `id`, `number`, `name`, `account`, `start`, `end`, `status`, `cancelledOn?`, `renewalOf?`. One per signal, plus a renewed, a healthy, a cancelled and a draft agreement that must not be flagged. |
| `entitlementBalances[]` | The Agreements balances data set's rows: `agreement`, `name`, `kind`, `periodStart`, `periodEnd`, `allowance`, `used`, `usedPercent`. |
| `invoices[]`, `timeEntries[]`, `staff[]` | Revenue and labor cost of the margin signals: 1,000 of revenue each, against 1,500, 900 and 500 of time at 100 an hour. |
| `expected[]` | Every card the detection finds: `kind`, `subjectKind`, `subjectId`, `severity`, and each reason's `code`, `severity` and figures (`count`, `baseline`, `percent`, `amount`, `days`, `date`, `name`, `financial`, `ticketCount` = the tickets of the evidence range). |
