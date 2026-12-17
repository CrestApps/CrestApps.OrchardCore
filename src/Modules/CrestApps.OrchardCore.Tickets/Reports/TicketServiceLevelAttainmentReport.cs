using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using YesSql;

namespace CrestApps.OrchardCore.Tickets.Reports;

/// <summary>
/// Service level attainment of the reader's tickets: of the targets completed in the period, the share met, for each
/// policy, metric and priority, beside the policy's goal.
/// </summary>
internal sealed class TicketServiceLevelAttainmentReport : IReport
{
    private readonly TicketReportData _data;
    private readonly IServiceLevelPolicyManager _policies;
    private readonly IEnumerable<IServiceLevelScopeProvider> _scopes;

    internal readonly IStringLocalizer S;

    public TicketServiceLevelAttainmentReport(
        TicketReportData data,
        IServiceLevelPolicyManager policies,
        IEnumerable<IServiceLevelScopeProvider> scopes,
        IStringLocalizer<TicketServiceLevelAttainmentReport> stringLocalizer)
    {
        _data = data;
        _policies = policies;
        _scopes = scopes;
        S = stringLocalizer;
    }

    public static string Name => "tickets-service-level-attainment";

    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<TicketServiceLevelAttainmentReport>("Ticket service level attainment");

    public static LocalizationSource Description { get; } = LocalizationSource.Create<TicketServiceLevelAttainmentReport>("Of the service-level targets completed in the period, the share met, for each policy, target and priority, beside the policy's goal.");

    public static string Category => ReportsConstants.Categories.Operations;

    public static Permission Permission => TicketsPermissions.ViewTicketReports;

    public static ReportDefaultDateRange DefaultDateRange { get; } = ReportDefaultDateRange.LastDays(30);

    public async Task<ReportDocument> RunAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _data.GetScopeAsync(context, cancellationToken) is not { } scope)
        {
            return TicketReportSections.NothingToShow(S);
        }

        var range = context.Filter.GetDateRange();
        var from = range.FromUtc ?? DateTime.MinValue;
        var to = range.ToUtc ?? DateTime.MaxValue;
        const string kind = TicketsConstants.RecordKind;
        var completedState = ServiceLevelTimerState.Completed;

        var completed = await _data.ReadTimersAsync(scope, rows => rows.Where(index => index.SubjectKind == kind && index.State == completedState && index.EndedUtc != null && index.EndedUtc >= from && index.EndedUtc <= to), cancellationToken);
        var policies = (await _policies.ListByScopeAsync(TicketsConstants.ServiceLevelScope, cancellationToken)).ToDictionary(policy => policy.ItemId, StringComparer.Ordinal);
        var names = await _data.GetNamesAsync(cancellationToken);
        var metricNames = await GetMetricNamesAsync(cancellationToken);
        var met = completed.Count(timer => ServiceLevelAttainment.IsMet(timer.ElapsedSeconds ?? 0, timer.TargetSeconds));

        var document = new ReportDocument()
            .Add(ReportSection.ForMetrics(S["Summary"].Value,
            [
                new ReportMetric(S["Targets completed"].Value, ReportFormat.Number(completed.Count)),
                new ReportMetric(S["Met"].Value, ReportFormat.Number(met)),
                new ReportMetric(S["Attainment"].Value, ServiceLevelAttainment.Percent(met, completed.Count) is { } attainment ? Percent(attainment) : null),
            ]));

        var rows = completed
            .GroupBy(timer => (Policy: timer.PolicyId ?? string.Empty, Metric: timer.Metric ?? string.Empty, Priority: timer.Priority ?? string.Empty))
            .Select(group =>
            {
                var policy = policies.GetValueOrDefault(group.Key.Policy);
                var groupMet = group.Count(timer => ServiceLevelAttainment.IsMet(timer.ElapsedSeconds ?? 0, timer.TargetSeconds));
                var percent = ServiceLevelAttainment.Percent(groupMet, group.Count());

                return (
                    Policy: policy?.Name ?? (string.IsNullOrEmpty(group.Key.Policy) ? S["No policy"].Value : group.Key.Policy),
                    Metric: metricNames.GetValueOrDefault(group.Key.Metric) ?? group.Key.Metric,
                    Priority: names.Priority(group.Key.Priority) ?? S["Any priority"].Value,
                    Completed: group.Count(),
                    Met: groupMet,
                    Percent: percent,
                    Goal: policy?.AttainmentGoalPercent);
            })
            .OrderBy(row => row.Policy, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Metric, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Priority, StringComparer.CurrentCultureIgnoreCase)
            .Select(row => new ReportRow(
            [
                row.Policy,
                row.Metric,
                row.Priority,
                ReportFormat.Number(row.Completed),
                ReportFormat.Number(row.Met),
                Percent(row.Percent),
                row.Goal is { } goal ? Percent(goal) : S["No goal"].Value,
                row.Goal is { } target && row.Percent is { } value ? (value >= target ? S["Reached"].Value : S["Missed"].Value) : string.Empty,
            ]))
            .ToList();

        var table = ReportSection.ForTable(S["By policy, target and priority"].Value,
            [
                new ReportColumn(S["Policy"].Value),
                new ReportColumn(S["Target"].Value),
                new ReportColumn(S["Priority"].Value),
                new ReportColumn(S["Completed"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Met"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Attainment"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Goal"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Goal reached"].Value),
            ],
            rows);
        table.Description = S["A target counts in the period it was completed; it is met when the work took no longer than it allowed. Running and cancelled targets don't count."].Value;
        table.EmptyMessage = S["No service-level targets were completed in these days."].Value;

        return document.Add(table);
    }

    private static string Percent(decimal? value)
        => value is { } percent ? percent.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) + " %" : "—";

    private async Task<Dictionary<string, string>> GetMetricNamesAsync(CancellationToken cancellationToken)
    {
        var provider = _scopes.FirstOrDefault(scope => scope.Name == TicketsConstants.ServiceLevelScope);

        return provider is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : (await provider.GetMetricsAsync(cancellationToken)).ToDictionary(option => option.Key, option => option.Name, StringComparer.Ordinal);
    }
}
