using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;

/// <summary>
/// What the professional services KPI reports share: the period of the report's dates, the KPIs computed as the viewer, the links to the
/// lists and the trend from the snapshots.
/// </summary>
internal abstract class ProfessionalServicesKpiReportBase
{
    private readonly IAuthorizationService _authorizationService;
    private readonly string _adminPrefix;
    private readonly UserManager<IUser> _users;
    private readonly IDisplayNameProvider _displayNames;

    protected ProfessionalServicesKpiReportBase(
        ProfessionalServicesKpiService kpis,
        ProfessionalServicesKpiSnapshotService snapshots,
        IAuthorizationService authorizationService,
        IOptions<AdminOptions> adminOptions,
        IStringLocalizer stringLocalizer,
        UserManager<IUser> users,
        IDisplayNameProvider displayNames)
    {
        Kpis = kpis;
        Snapshots = snapshots;
        _authorizationService = authorizationService;
        _adminPrefix = adminOptions.Value.AdminUrlPrefix;
        _users = users;
        _displayNames = displayNames;
        S = stringLocalizer;
    }

    protected ProfessionalServicesKpiService Kpis { get; }

    protected ProfessionalServicesKpiSnapshotService Snapshots { get; }

    protected IStringLocalizer S { get; }

    protected static ReportDefaultDateRange Last30Days { get; } = ReportDefaultDateRange.LastDays(30);

    /// <summary>
    /// Computes the KPIs of the report's dates as the viewer.
    /// </summary>
    /// <param name="context">The report's context.</param>
    /// <param name="money">Whether the report shows the profitability of agreements and projects, which each block computes
    /// one agreement and one project at a time.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    protected async Task<(ProfessionalServicesKpiCalculator Calculator, KpiPeriod Period, DateOnly AsOf)> ComputeAsync(ReportContext context, bool money, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var range = context.Filter.GetDateRange();
        var (period, asOf) = await Kpis.ResolveAsync(range.FromUtc, range.ToUtc);
        var calculator = await Kpis.ComputeAsync(context.User, period, money ? new KpiLoadOptions(period, Projects: true) : null, cancellationToken);

        return (calculator, period, asOf);
    }

    /// <summary>
    /// The address of an admin list, such as <c>tickets</c>.
    /// </summary>
    protected string AdminUrl(string path)
        => $"~/{_adminPrefix}/{path}";

    /// <summary>
    /// What a table cell shows when its KPI has nothing to measure.
    /// </summary>
    protected const string NoValue = "-";

    // The formatters give null when there is nothing to measure: a KPI card then shows "No data" and no line about its
    // value, and a table cell shows NoValue.
    protected static string Percent(decimal? value)
        => value is { } number ? number.ToString("0.0", CultureInfo.CurrentCulture) + "%" : null;

    protected static string Decimal(decimal? value)
        => value is { } number ? number.ToString("0.##", CultureInfo.CurrentCulture) : null;

    protected static string Duration(long? seconds)
        => seconds is { } value ? ReportFormat.Duration(value) : null;

    /// <summary>
    /// A KPI card. With nothing to measure its value is null, so it shows "No data", and the hint is left out, as a
    /// line such as "90% within -." would only repeat that.
    /// </summary>
    protected static ReportMetric Metric(string label, string value, string hint = null)
        => new(label, value, value is null ? null : hint);

    protected static string Hours(long minutes)
        => (minutes / 60m).ToString("0.#", CultureInfo.CurrentCulture);

    /// <summary>
    /// Adds, at the top of the report, what its figures leave out: data sets that couldn't be read or were cut off, and
    /// amounts with no exchange rate to the reporting currency. A figure computed without them looks real, so it says so.
    /// </summary>
    /// <param name="document">The report.</param>
    /// <param name="calculator">The KPIs of the report.</param>
    /// <param name="money">Whether the report shows money, so amounts with no exchange rate matter to it.</param>
    protected ReportDocument WithIssues(ReportDocument document, ProfessionalServicesKpiCalculator calculator, bool money)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(calculator);

        var issues = calculator.Issues.Where(issue => money || issue.Kind is KpiDataIssueKind.Unreadable or KpiDataIssueKind.Truncated).ToList();

        if (issues.Count == 0)
        {
            return document;
        }

        var section = ReportSection.ForTable(S["Incomplete data"].Value,
            [
                new ReportColumn(S["Data"].Value),
                new ReportColumn(S["What is left out"].Value),
            ],
            issues.Select(issue => new ReportRow(
            [
                $"{issue.Source} / {issue.DataSet}",
                issue.Kind switch
                {
                    KpiDataIssueKind.Unreadable => S["It couldn't be read, so none of its records are counted. The site's log has the error."].Value,
                    KpiDataIssueKind.Truncated => S["It has more than {0} rows, so only the first {0} are counted.", ReportFormat.Number(ProfessionalServicesAnalyticsConstants.MaxRows)].Value,
                    KpiDataIssueKind.NotPermitted => S["You may not see the figures of agreements, so no agreement's profitability is shown."].Value,
                    KpiDataIssueKind.NoProfitability => S["{0} agreements have revenue or costs in a currency with no exchange rate to their own, so their profitability is left out.", ReportFormat.Number(issue.Count)].Value,
                    _ => S["{0} amounts in {1} have no exchange rate to {2}, so they are left out.", ReportFormat.Number(issue.Count), issue.Currency, calculator.Currency].Value,
                },
            ])));

        section.Description = S["The figures below leave these records out, so some may be lower than they should be."].Value;
        document.Sections.Insert(0, section);

        return document;
    }

    /// <summary>
    /// The names to show for people by user ID: their display name, else their user name, else the ID.
    /// </summary>
    protected async Task<IReadOnlyDictionary<string, string>> PersonNamesAsync(IEnumerable<string> userIds, CancellationToken cancellationToken)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var userId in userIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            var user = _users is null ? null : await _users.FindByIdAsync(userId);
            var name = user is null || _displayNames is null ? null : await _displayNames.GetAsync(user, cancellationToken);

            names[userId] = !string.IsNullOrWhiteSpace(name) ? name : user?.UserName ?? userId;
        }

        return names;
    }

    /// <summary>
    /// The name to show for an agreement: its number and name, else its ID.
    /// </summary>
    protected static string AgreementName(ProfessionalServicesKpiCalculator calculator, string agreementId)
    {
        ArgumentNullException.ThrowIfNull(calculator);

        var agreement = calculator.FindAgreement(agreementId);
        var name = string.Join(" ", new[] { agreement?.Number, agreement?.Name }.Where(part => !string.IsNullOrWhiteSpace(part)));

        return name.Length == 0 ? agreementId : name;
    }

    /// <summary>
    /// A line chart of KPIs over the snapshots of the period; <see langword="null"/> without
    /// <see cref="ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends"/>, as a snapshot counts the whole site while the rest of
    /// the report counts only what the viewer may see.
    /// </summary>
    protected async Task<ReportSection> TrendAsync(ClaimsPrincipal user, string title, KpiPeriod period, IReadOnlyList<(string Name, string Label)> kpis, CancellationToken cancellationToken)
    {
        if (!await _authorizationService.AuthorizeAsync(user, ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends))
        {
            return null;
        }

        var snapshots = await Snapshots.ListAsync(period, cancellationToken);

        if (snapshots.Count < 2)
        {
            return null;
        }

        var section = ReportSection.ForChart(title, new ReportChart
        {
            Type = ReportChartType.Line,
            Labels = [.. snapshots.Select(snapshot => snapshot.Date.ToString("d", CultureInfo.CurrentCulture))],
            Datasets = [.. kpis.Select(kpi => new ReportChartDataset(kpi.Label, snapshots.Select(snapshot => (double)(snapshot.Values.GetValueOrDefault(kpi.Name) ?? 0))))],
        }, width: 12);

        section.Description = S["The whole site, from the KPIs kept every night. The rest of the report counts what you may see."].Value;

        return section;
    }
}

/// <summary>
/// The service and delivery KPIs: utilization, service levels, response and resolution times, first contact
/// resolution, CSAT, reopen rate, the backlog, time approval compliance and change success, over the records the viewer
/// may see.
/// </summary>
internal sealed class ProfessionalServicesKpisReport : ProfessionalServicesKpiReportBase, IReport
{
    // The kinds of entitlement the report shows, as the balances data set names them.
    private const string HoursKind = "Hours";
    private const string IncidentsKind = "Incidents";

    public ProfessionalServicesKpisReport(
        ProfessionalServicesKpiService kpis,
        ProfessionalServicesKpiSnapshotService snapshots,
        IAuthorizationService authorizationService,
        IOptions<AdminOptions> adminOptions,
        IStringLocalizer<ProfessionalServicesKpisReport> stringLocalizer,
        UserManager<IUser> users = null,
        IDisplayNameProvider displayNames = null)
        : base(kpis, snapshots, authorizationService, adminOptions, stringLocalizer, users, displayNames)
    {
    }

    public static string Name => "professional-services-kpis";

    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProfessionalServicesKpisReport>("Professional services KPIs");

    public static LocalizationSource Description { get; } = LocalizationSource.Create<ProfessionalServicesKpisReport>("The service and delivery KPIs of professional services: utilization, service level attainment, response and resolution times, first contact resolution, CSAT, reopen rate, the backlog, time approval compliance and change success.");

    public static string Category => ReportsConstants.Categories.Executive;

    public static Permission Permission => ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics;

    public static ReportDefaultDateRange DefaultDateRange => Last30Days;

    public async Task<ReportDocument> RunAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        var (calculator, period, asOf) = await ComputeAsync(context, money: false, cancellationToken);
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
        var met = sla.Sum(row => row.Met);
        var completed = sla.Sum(row => row.Completed);
        var people = await PersonNamesAsync(utilization.Staff.Select(row => row.Staff), cancellationToken);

        // The balances are of the period that holds today, whatever the report's dates. Entitlements of money are left to
        // the agreement's own reports, as this one shows no money.
        var today = await Kpis.GetTodayAsync();
        var entitlements = ReportSection.ForTable(S["Entitlement consumption"].Value,
            [
                new ReportColumn(S["Agreement"].Value),
                new ReportColumn(S["Entitlement"].Value),
                new ReportColumn(S["Allowance"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Used"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Used %"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Runs out"].Value, ReportColumnAlign.End),
            ],
            calculator.EntitlementBalances
                .Where(balance => IsKind(balance, HoursKind) || IsKind(balance, IncidentsKind))
                .Select(balance => (Balance: balance, Row: ProfessionalServicesKpiCalculator.EntitlementConsumption(balance, today)))
                .Where(item => item.Row.Allowance > 0 || item.Row.Used > 0)
                .Select(item => new ReportRow(
                [
                    AgreementName(calculator, item.Row.Agreement),
                    item.Row.Name,
                    Quantity(item.Balance, item.Row.Allowance),
                    Quantity(item.Balance, item.Row.Used),
                    Percent(item.Row.ConsumptionPercent) ?? NoValue,
                    item.Row.ForecastExhaustionDate?.ToString("d", CultureInfo.CurrentCulture) ?? NoValue,
                ])));

        entitlements.Description = S["The balances of the entitlement periods that hold today. The percent is of everything available: the allowance, what was carried over and what was bought."].Value;

        var document = new ReportDocument()
            .Add(ReportSection.ForMetrics(S["Service"].Value,
            [
                Metric(S["Service level attainment"].Value, Percent(ProfessionalServicesKpiCalculator.Percent(met, completed)), S["{0} of {1} targets met.", met, completed].Value).WithDescription(S["Targets that ended without a breach over targets that ended."].Value).WithUrl(tickets),
                Metric(S["Median first response"].Value, Duration(times.FirstResponse.MedianSeconds), S["90% within {0}.", Duration(times.FirstResponse.P90Seconds)].Value).WithUrl(tickets),
                Metric(S["Median resolution"].Value, Duration(times.Resolution.MedianSeconds), S["90% within {0}.", Duration(times.Resolution.P90Seconds)].Value).WithUrl(tickets),
                Metric(S["First contact resolution"].Value, Percent(firstContact.Percent), S["{0} of {1} solved tickets.", firstContact.Numerator, firstContact.Denominator].Value).WithUrl(tickets),
                Metric(S["CSAT"].Value, Decimal(csat.AverageRating), S["{0} of {1} surveys answered.", csat.Responses, csat.SurveysSent].Value).WithUrl(tickets),
                Metric(S["Reopen rate"].Value, Percent(reopen.Percent)).WithUrl(tickets),
                Metric(S["Open tickets"].Value, ReportFormat.Number(backlog.OpenTickets)).WithUrl(tickets),
            ]))
            .Add(ReportSection.ForMetrics(S["Delivery"].Value,
            [
                Metric(S["Utilization"].Value, Percent(utilization.Total.Percent), S["{0} billable hours of {1} available.", Hours(utilization.Total.UtilizationMinutes), Hours(utilization.Total.CapacityMinutes)].Value).WithUrl(AdminUrl("time/approvals")),
                Metric(S["Time approval compliance"].Value, Percent(compliance.Percent), S["{0} late, {1} missing.", compliance.Late, compliance.Missing].Value).WithUrl(AdminUrl("time/approvals")),
                Metric(S["Change success rate"].Value, Percent(changes.Percent), S["{0} of {1} changes without a back-out.", changes.Numerator, changes.Denominator].Value).WithUrl(AdminUrl("tickets/changes")),
            ]))
            .Add(ReportSection.ForTable(S["Service levels"].Value,
            [
                new ReportColumn(S["Metric"].Value),
                new ReportColumn(S["Priority"].Value),
                new ReportColumn(S["Completed"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Met"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Attainment"].Value, ReportColumnAlign.End),
            ],
            sla.Select(row => new ReportRow([row.Metric, row.Priority, ReportFormat.Number(row.Completed), ReportFormat.Number(row.Met), Percent(row.Percent) ?? NoValue]))))
            .Add(ReportSection.ForTable(S["Utilization"].Value,
            [
                new ReportColumn(S["Person"].Value),
                new ReportColumn(S["Billable hours"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Available hours"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Utilization"].Value, ReportColumnAlign.End),
            ],
            utilization.Staff.Select(row => new ReportRow([people.GetValueOrDefault(row.Staff ?? string.Empty) ?? row.Staff, Hours(row.UtilizationMinutes), Hours(row.CapacityMinutes), Percent(row.Percent) ?? NoValue]))))
            .Add(entitlements)
            .Add(ReportSection.ForBars(S["Open tickets by age (days)"].Value,
                backlog.Buckets.Select(bucket => new ReportBar(bucket.Bucket, ReportFormat.Number(bucket.Count), backlog.OpenTickets == 0 ? 0 : (double)bucket.Count / backlog.OpenTickets))));

        if (await TrendAsync(context.User, S["Trend"].Value, period,
            [
                (ProfessionalServicesKpiNames.UtilizationPercent, S["Utilization %"].Value),
                (ProfessionalServicesKpiNames.SlaAttainmentPercent, S["Service level attainment %"].Value),
                (ProfessionalServicesKpiNames.FirstContactResolutionPercent, S["First contact resolution %"].Value),
            ], cancellationToken) is { } trend)
        {
            document.Add(trend);
        }

        return WithIssues(document, calculator, money: false);
    }

    private static bool IsKind(KpiEntitlementBalance balance, string kind)
        => string.Equals(balance.Kind, kind, StringComparison.OrdinalIgnoreCase);

    // An amount of an entitlement with its unit: hours are kept in minutes.
    private string Quantity(KpiEntitlementBalance balance, decimal amount)
        => IsKind(balance, HoursKind)
            ? S["{0} hours", Hours((long)Math.Round(amount))].Value
            : S["{0} incidents", Decimal(amount)].Value;
}

/// <summary>
/// The financial KPIs: realization, agreement profitability and effective hourly rate, recurring revenue, project
/// margin, unbilled work, receivables and DSO, in the reporting currency.
/// </summary>
internal sealed class ProfessionalServicesFinancialKpisReport : ProfessionalServicesKpiReportBase, IReport
{
    private readonly IMoneyFormatter _money;

    public ProfessionalServicesFinancialKpisReport(
        ProfessionalServicesKpiService kpis,
        ProfessionalServicesKpiSnapshotService snapshots,
        IAuthorizationService authorizationService,
        IOptions<AdminOptions> adminOptions,
        IMoneyFormatter money,
        IStringLocalizer<ProfessionalServicesFinancialKpisReport> stringLocalizer,
        UserManager<IUser> users = null,
        IDisplayNameProvider displayNames = null)
        : base(kpis, snapshots, authorizationService, adminOptions, stringLocalizer, users, displayNames)
    {
        _money = money;
    }

    public static string Name => "professional-services-financial-kpis";

    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProfessionalServicesFinancialKpisReport>("Professional services financial KPIs");

    public static LocalizationSource Description { get; } = LocalizationSource.Create<ProfessionalServicesFinancialKpisReport>("The financial KPIs of professional services: billable realization, agreement profitability and effective hourly rate, MRR, ARR and churn, project margin, unbilled work, receivables aging and DSO.");

    public static string Category => ReportsConstants.Categories.Executive;

    public static Permission Permission => ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials;

    public static ReportDefaultDateRange DefaultDateRange => Last30Days;

    public async Task<ReportDocument> RunAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        var (calculator, period, asOf) = await ComputeAsync(context, money: true, cancellationToken);
        var currency = calculator.Currency;
        string Money(decimal? amount) => amount is { } value ? _money.Format(value, currency) : null;

        var realization = calculator.BillableRealization(period, asOf);
        var recurring = calculator.RecurringRevenue(period);
        var wip = calculator.UnbilledWip(asOf);
        var dso = calculator.Dso(period, asOf);

        // The agreements with revenue, time or costs in the period.
        var agreements = calculator.AgreementEconomics
            .Where(row => row.Revenue != 0 || row.MinutesWorked != 0 || row.LaborCost != 0 || row.Expenses != 0 || row.Parts != 0)
            .ToList();
        var projects = calculator.Projects
            .Select(project => calculator.ProjectEconomics(project.Id, asOf))
            .Where(row => row.BudgetAtCompletion != 0 || row.ActualCost != 0 || row.BilledToDate != 0)
            .ToList();
        var projectNames = calculator.Projects.Where(project => project.Id is not null).GroupBy(project => project.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First().Name ?? group.Key, StringComparer.Ordinal);
        var billingReview = AdminUrl("commerce/billing-review");
        var invoices = AdminUrl("invoices");

        var document = new ReportDocument()
            .Add(ReportSection.ForMetrics(S["Financial"].Value,
            [
                Metric(S["Realization"].Value, Percent(realization.Percent), S["{0} billed of {1} at standard rates.", Money(realization.BilledAmount), Money(realization.StandardValue)].Value).WithUrl(billingReview),
                Metric(S["MRR"].Value, Money(recurring.MrrAtEnd), S["{0} new, {1} churned.", Money(recurring.NewMrr), Money(recurring.ChurnedMrr)].Value),
                Metric(S["ARR"].Value, Money(recurring.Arr)),
                Metric(S["Churn"].Value, Percent(recurring.ChurnPercent)),
                Metric(S["Unbilled work"].Value, Money(wip.Total), S["{0} items not on an invoice.", wip.Items].Value).WithUrl(billingReview),
                Metric(S["Receivables"].Value, Money(dso.Receivables)).WithUrl(invoices),
                Metric(S["DSO"].Value, Decimal(dso.Dso)).WithDescription(S["Days of sales still owed."].Value).WithUrl(invoices),
            ]))
            .Add(ReportSection.ForTable(S["Agreement profitability"].Value,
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
                AgreementName(calculator, row.Agreement),
                Money(row.Revenue),
                Hours(row.MinutesWorked),
                Money(row.EffectiveHourlyRate) ?? NoValue,
                Money(row.LaborCost),
                Money(row.Expenses + row.Parts),
                Money(row.Profit),
                Percent(row.MarginPercent) ?? NoValue,
            ]))))
            .Add(ReportSection.ForTable(S["Project margin"].Value,
            [
                new ReportColumn(S["Project"].Value),
                new ReportColumn(S["Budget"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Actual cost"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Estimate at completion"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Forecast margin"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Margin"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Billed to date"].Value, ReportColumnAlign.End),
            ],
            projects.Select(row => new ReportRow(
            [
                projectNames.GetValueOrDefault(row.Project ?? string.Empty) ?? row.Project,
                Money(row.BudgetAtCompletion),
                Money(row.ActualCost),
                Money(row.EstimateAtCompletion) ?? NoValue,
                Money(row.ForecastMargin) ?? NoValue,
                Percent(row.ForecastMarginPercent) ?? NoValue,
                Money(row.BilledToDate),
            ]))))
            .Add(ReportSection.ForTable(S["Receivables aging"].Value,
            [
                new ReportColumn(S["Days past due"].Value),
                new ReportColumn(S["Amount"].Value, ReportColumnAlign.End),
            ],
            dso.ArAging.Select(bucket => new ReportRow([bucket.Bucket, Money(bucket.Amount)]))))
            .Add(ReportSection.ForTable(S["Unbilled work by age"].Value,
            [
                new ReportColumn(S["Days since approved"].Value),
                new ReportColumn(S["Items"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Amount"].Value, ReportColumnAlign.End),
            ],
            wip.Buckets.Select(bucket => new ReportRow([bucket.Bucket, ReportFormat.Number(bucket.Count), Money(bucket.Amount)]))));

        if (await TrendAsync(context.User, S["Trend"].Value, period,
            [
                (ProfessionalServicesKpiNames.RealizationPercent, S["Realization %"].Value),
                (ProfessionalServicesKpiNames.ChurnPercent, S["Churn %"].Value),
            ], cancellationToken) is { } trend)
        {
            document.Add(trend);
        }

        return WithIssues(document, calculator, money: true);
    }
}
