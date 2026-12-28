using CrestApps.Core;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The one rule of what approved time cost, for a project's actuals and an agreement's profitability: the cost rate of
/// the entry's rate snapshot, or, for an entry no snapshot priced (a stage that isn't billed), the cost rate the
/// resolver gives its person, role and stage on its day. Approvals read are kept, so use one instance per read.
/// </summary>
internal sealed class TimeEntryCosts
{
    private readonly IServiceProvider _services;
    private readonly IRateResolver _rates;
    private readonly Dictionary<string, TimeApproval> _approvals = new(StringComparer.Ordinal);

    public TimeEntryCosts(IServiceProvider services, IRateResolver rates)
    {
        _services = services;
        _rates = rates;
    }

    /// <summary>
    /// Gets the minutes an approved or posted entry costs, 0 for one that costs nothing (yet).
    /// </summary>
    public static int CostedMinutes(TimeEntry entry)
        => entry is { ApprovalState: TimeEntryApprovalState.Approved or TimeEntryApprovalState.Posted, EndUtc: { } end } && end > entry.StartUtc
            ? (int)Math.Round((end - entry.StartUtc).TotalMinutes, MidpointRounding.AwayFromZero)
            : 0;

    /// <summary>
    /// Gets the approval of an entry's period.
    /// </summary>
    public async Task<TimeApproval> ApprovalOfAsync(TimeEntry entry, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(entry.ApprovalId))
        {
            return null;
        }

        if (!_approvals.TryGetValue(entry.ApprovalId, out var approval))
        {
            _approvals[entry.ApprovalId] = approval = await _services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(entry.ApprovalId, cancellationToken);
        }

        return approval;
    }

    /// <summary>
    /// Gets an entry's cost per hour and its currency.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="project">The project whose rates apply, if any.</param>
    /// <param name="agreement">The agreement whose rates apply, if any.</param>
    /// <param name="currency">The currency of what the time was spent on: that of an entry with no known cost, too.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<(decimal Rate, string Currency)> CostRateOfAsync(TimeEntry entry, RecordRef project, RecordRef agreement, string currency, CancellationToken cancellationToken)
    {
        if (entry.TryGet<RateSnapshot>(out var snapshot) && snapshot.CostRate is { } cost)
        {
            return (cost, snapshot.Currency ?? currency);
        }

        var approval = await ApprovalOfAsync(entry, cancellationToken);
        var resolution = await _rates.ResolveAsync(new RateRequest
        {
            WorkStartUtc = entry.StartUtc,
            TimeZoneId = approval?.TimeZoneId,
            WorkRoleId = entry.WorkRoleId,
            TimeStageId = entry.StageId,
            StageBillable = false,
            Project = project,
            Agreement = agreement,
            Currency = currency,
            StaffMemberId = approval?.StaffMemberId,
        }, cancellationToken);

        return resolution?.CostRate is { } resolved ? (resolved.Amount, resolved.Currency ?? currency) : (0m, currency);
    }
}
