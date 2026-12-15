using System.Globalization;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Psa.Analytics.Kpis;
using CrestApps.OrchardCore.Psa.Analytics.Models;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Psa.Analytics.Reports;

/// <summary>
/// What the PSA KPI reports share: the period of the report's dates, the KPIs computed as the viewer, the links to the
/// lists and the trend from the snapshots.
/// </summary>
internal abstract class PsaKpiReportBase
{
    private readonly string _adminPrefix;

    protected PsaKpiReportBase(IServiceProvider services, IStringLocalizer stringLocalizer)
    {
        Services = services;
        Kpis = services.GetRequiredService<PsaKpiService>();
        Snapshots = services.GetRequiredService<PsaKpiSnapshotService>();
        S = stringLocalizer;
        _adminPrefix = services.GetRequiredService<IOptions<AdminOptions>>().Value.AdminUrlPrefix;
    }

    protected IServiceProvider Services { get; }

    protected PsaKpiService Kpis { get; }

    protected PsaKpiSnapshotService Snapshots { get; }

    protected IStringLocalizer S { get; }

    protected static ReportDefaultDateRange Last30Days { get; } = ReportDefaultDateRange.LastDays(30);

    protected async Task<(PsaKpiCalculator Calculator, KpiPeriod Period, DateOnly AsOf)> ComputeAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var range = context.Filter.GetDateRange();
        var (period, asOf) = await Kpis.ResolveAsync(range.FromUtc, range.ToUtc);
        var calculator = await Kpis.ComputeAsync(context.User, period, cancellationToken);

        return (calculator, period, asOf);
    }

    /// <summary>
    /// The address of an admin list, such as <c>tickets</c>.
    /// </summary>
    protected string AdminUrl(string path)
        => $"~/{_adminPrefix}/{path}";

    protected static string Percent(decimal? value)
        => value is { } number ? number.ToString("0.0", CultureInfo.CurrentCulture) + "%" : "-";

    protected static string Decimal(decimal? value)
        => value is { } number ? number.ToString("0.##", CultureInfo.CurrentCulture) : "-";

    protected static string Duration(long? seconds)
        => seconds is { } value ? ReportFormat.Duration(value) : "-";

    protected static string Hours(long minutes)
        => (minutes / 60m).ToString("0.#", CultureInfo.CurrentCulture);

    /// <summary>
    /// A line chart of KPIs over the snapshots of the period.
    /// </summary>
    protected async Task<ReportSection> TrendAsync(string title, KpiPeriod period, IReadOnlyList<(string Name, string Label)> kpis, CancellationToken cancellationToken)
    {
        var snapshots = await Snapshots.ListAsync(period, cancellationToken);

        if (snapshots.Count < 2)
        {
            return null;
        }

        return ReportSection.ForChart(title, new ReportChart
        {
            Type = ReportChartType.Line,
            Labels = [.. snapshots.Select(snapshot => snapshot.Date.ToString("d", CultureInfo.CurrentCulture))],
            Datasets = [.. kpis.Select(kpi => new ReportChartDataset(kpi.Label, snapshots.Select(snapshot => (double)(snapshot.Values.GetValueOrDefault(kpi.Name) ?? 0))))],
        }, width: 12);
    }
}

/// <summary>
/// The service and delivery KPIs: utilization, service levels, response and resolution times, first contact
/// resolution, CSAT, reopen rate, the backlog, time approval compliance and change success, over the records the viewer
/// may see.
/// </summary>
internal sealed class PsaKpisReport : PsaKpiReportBase, IReport
{
    public PsaKpisReport(IServiceProvider services, IStringLocalizer<PsaKpisReport> stringLocalizer)
        : base(services, stringLocalizer)
    {
    }

    public static string Name => "psa-kpis";

    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<PsaKpisReport>("PSA KPIs");

    public static LocalizationSource Description { get; } = LocalizationSource.Create<PsaKpisReport>("The service and delivery KPIs of the PSA: utilization, service level attainment, response and resolution times, first contact resolution, CSAT, reopen rate, the backlog, time approval compliance and change success.");

    public static string Category => ReportsConstants.Categories.Executive;

    public static Permission Permission => PsaAnalyticsPermissions.ViewPsaAnalytics;

    public static ReportDefaultDateRange DefaultDateRange => Last30Days;

    public async Task<ReportDocument> RunAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        var (calculator, period, asOf) = await ComputeAsync(context, cancellationToken);
        var utilization = calculator.Utilization(period);
        var sla = calculator.SlaAttainment(period);
        var times = calculator.ResponseAndResolutionTimes(period);
        var firstContact = calculator.FirstContactResolution(period);
        var csat = calculator.Csat(period);
        var reopen = calculator.ReopenRate(period);
        var backlog = calculator.BacklogAging(asOf);
        var compliance = calculator.TimeApprovalCompliance(period);
        var changes = calculator.ChangeSuccessRate(period);

        var tickets = AdminUrl("tickets");
        var document = new ReportDocument()
            .Add(ReportSection.ForMetrics(S["Service"].Value,
            [
                new ReportMetric(S["Service level attainment"].Value, Percent(PsaKpiCalculator.Percent(sla.Sum(row => row.Met), sla.Sum(row => row.Completed))), S["Timers met over timers completed."].Value).WithUrl(tickets),
                new ReportMetric(S["Median first response"].Value, Duration(times.FirstResponse.MedianSeconds), S["90% within {0}.", Duration(times.FirstResponse.P90Seconds)].Value).WithUrl(tickets),
                new ReportMetric(S["Median resolution"].Value, Duration(times.Resolution.MedianSeconds), S["90% within {0}.", Duration(times.Resolution.P90Seconds)].Value).WithUrl(tickets),
                new ReportMetric(S["First contact resolution"].Value, Percent(firstContact.Percent), S["{0} of {1} solved tickets.", firstContact.Numerator, firstContact.Denominator].Value).WithUrl(tickets),
                new ReportMetric(S["CSAT"].Value, Decimal(csat.AverageRating), S["{0} of {1} surveys answered.", csat.Responses, csat.SurveysSent].Value).WithUrl(tickets),
                new ReportMetric(S["Reopen rate"].Value, Percent(reopen.Percent)).WithUrl(tickets),
                new ReportMetric(S["Open tickets"].Value, ReportFormat.Number(backlog.OpenTickets)).WithUrl(tickets),
            ]))
            .Add(ReportSection.ForMetrics(S["Delivery"].Value,
            [
                new ReportMetric(S["Utilization"].Value, Percent(utilization.Total.Percent), S["{0} billable hours of {1} available.", Hours(utilization.Total.UtilizationMinutes), Hours(utilization.Total.CapacityMinutes)].Value).WithUrl(AdminUrl("time/approvals")),
                new ReportMetric(S["Time approval compliance"].Value, Percent(compliance.Percent), S["{0} late, {1} missing.", compliance.Late, compliance.Missing].Value).WithUrl(AdminUrl("time/approvals")),
                new ReportMetric(S["Change success rate"].Value, Percent(changes.Percent), S["{0} of {1} changes without a back-out.", changes.Numerator, changes.Denominator].Value).WithUrl(AdminUrl("tickets/changes")),
            ]))
            .Add(ReportSection.ForTable(S["Service Levels"].Value,
            [
                new ReportColumn(S["Metric"].Value),
                new ReportColumn(S["Priority"].Value),
                new ReportColumn(S["Completed"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Met"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Attainment"].Value, ReportColumnAlign.End),
            ],
            sla.Select(row => new ReportRow([row.Metric, row.Priority, ReportFormat.Number(row.Completed), ReportFormat.Number(row.Met), Percent(row.Percent)]))))
            .Add(ReportSection.ForTable(S["Utilization"].Value,
            [
                new ReportColumn(S["Person"].Value),
                new ReportColumn(S["Billable hours"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Available hours"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Utilization"].Value, ReportColumnAlign.End),
            ],
            utilization.Staff.Select(row => new ReportRow([row.Staff, Hours(row.UtilizationMinutes), Hours(row.CapacityMinutes), Percent(row.Percent)]))))
            .Add(ReportSection.ForBars(S["Open Tickets by Age (days)"].Value,
                backlog.Buckets.Select(bucket => new ReportBar(bucket.Bucket, ReportFormat.Number(bucket.Count), backlog.OpenTickets == 0 ? 0 : (double)bucket.Count / backlog.OpenTickets))));

        if (await TrendAsync(S["Trend"].Value, period,
            [
                (PsaKpiNames.UtilizationPercent, S["Utilization %"].Value),
                (PsaKpiNames.SlaAttainmentPercent, S["Service level attainment %"].Value),
                (PsaKpiNames.FirstContactResolutionPercent, S["First contact resolution %"].Value),
            ], cancellationToken) is { } trend)
        {
            document.Add(trend);
        }

        return document;
    }
}

/// <summary>
/// The financial KPIs: realization, agreement profitability and effective hourly rate, recurring revenue, unbilled
/// work, receivables and DSO.
/// </summary>
internal sealed class PsaFinancialKpisReport : PsaKpiReportBase, IReport
{
    private readonly IMoneyFormatter _money;

    public PsaFinancialKpisReport(IServiceProvider services, IMoneyFormatter money, IStringLocalizer<PsaFinancialKpisReport> stringLocalizer)
        : base(services, stringLocalizer)
    {
        _money = money;
    }

    public static string Name => "psa-financial-kpis";

    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<PsaFinancialKpisReport>("PSA Financial KPIs");

    public static LocalizationSource Description { get; } = LocalizationSource.Create<PsaFinancialKpisReport>("The financial KPIs of the PSA: billable realization, agreement profitability and effective hourly rate, MRR, ARR and churn, unbilled work, receivables aging and DSO.");

    public static string Category => ReportsConstants.Categories.Executive;

    public static Permission Permission => PsaAnalyticsPermissions.ViewPsaFinancials;

    public static ReportDefaultDateRange DefaultDateRange => Last30Days;

    public async Task<ReportDocument> RunAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        var (calculator, period, asOf) = await ComputeAsync(context, cancellationToken);
        var currency = Services.GetService<IExchangeRateService>() is { } rates ? await rates.GetBaseCurrencyAsync(cancellationToken) : null;
        string Money(decimal? amount) => amount is { } value ? _money.Format(value, currency) : "-";

        var realization = calculator.BillableRealization(period, asOf);
        var recurring = calculator.RecurringRevenue(period);
        var wip = calculator.UnbilledWip(asOf);
        var dso = calculator.Dso(period, asOf);
        var agreements = calculator.AgreementEconomics(period);
        var billingReview = AdminUrl("commerce/billing-review");
        var invoices = AdminUrl("invoices");

        var document = new ReportDocument()
            .Add(ReportSection.ForMetrics(S["Financial"].Value,
            [
                new ReportMetric(S["Realization"].Value, Percent(realization.Percent), S["{0} billed of {1} at standard rates.", Money(realization.BilledAmount), Money(realization.StandardValue)].Value).WithUrl(billingReview),
                new ReportMetric(S["MRR"].Value, Money(recurring.MrrAtEnd), S["{0} new, {1} churned.", Money(recurring.NewMrr), Money(recurring.ChurnedMrr)].Value),
                new ReportMetric(S["ARR"].Value, Money(recurring.Arr)),
                new ReportMetric(S["Churn"].Value, Percent(recurring.ChurnPercent)),
                new ReportMetric(S["Unbilled work"].Value, Money(wip.Total), S["{0} items not on an invoice.", wip.Items].Value).WithUrl(billingReview),
                new ReportMetric(S["Receivables"].Value, Money(dso.Receivables)).WithUrl(invoices),
                new ReportMetric(S["DSO"].Value, Decimal(dso.Dso), S["Days of sales still owed."].Value).WithUrl(invoices),
            ]))
            .Add(ReportSection.ForTable(S["Agreement Profitability"].Value,
            [
                new ReportColumn(S["Agreement"].Value),
                new ReportColumn(S["Revenue"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Hours"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Effective hourly rate"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Labor cost"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Expenses"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Profit"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Margin"].Value, ReportColumnAlign.End),
            ],
            agreements.Select(row => new ReportRow(
            [
                row.Agreement,
                Money(row.Revenue),
                Hours(row.MinutesWorked),
                Money(row.EffectiveHourlyRate),
                Money(row.LaborCost),
                Money(row.Expenses + row.Parts),
                Money(row.Profit),
                Percent(row.MarginPercent),
            ]))))
            .Add(ReportSection.ForTable(S["Receivables Aging"].Value,
            [
                new ReportColumn(S["Days past due"].Value),
                new ReportColumn(S["Amount"].Value, ReportColumnAlign.End),
            ],
            dso.ArAging.Select(bucket => new ReportRow([bucket.Bucket, Money(bucket.Amount)]))))
            .Add(ReportSection.ForTable(S["Unbilled Work by Age"].Value,
            [
                new ReportColumn(S["Days since approved"].Value),
                new ReportColumn(S["Items"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Amount"].Value, ReportColumnAlign.End),
            ],
            wip.Buckets.Select(bucket => new ReportRow([bucket.Bucket, ReportFormat.Number(bucket.Count), Money(bucket.Amount)]))));

        if (await TrendAsync(S["Trend"].Value, period,
            [
                (PsaKpiNames.RealizationPercent, S["Realization %"].Value),
                (PsaKpiNames.ChurnPercent, S["Churn %"].Value),
            ], cancellationToken) is { } trend)
        {
            document.Add(trend);
        }

        return document;
    }
}
