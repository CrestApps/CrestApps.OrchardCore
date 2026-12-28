using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Drivers;

/// <summary>
/// Shows a time approval: its row in the Time Approvals list (List and Grid layouts) and the cards of its page
/// (Summary, Time and History).
/// </summary>
internal sealed class TimeApprovalDisplayDriver : DisplayDriver<TimeApproval>
{
    private static readonly LocalizationSource _summarySource = LocalizationSource.Create<TimeApprovalDisplayDriver>("Summary");
    private static readonly LocalizationSource _timeSource = LocalizationSource.Create<TimeApprovalDisplayDriver>("Time");
    private static readonly LocalizationSource _historySource = LocalizationSource.Create<TimeApprovalDisplayDriver>("History");

    private const string DetailAdmin = "DetailAdmin";

    private readonly TimeApprovalPeriodReader _reader;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public TimeApprovalDisplayDriver(TimeApprovalPeriodReader reader, ILocalClock localClock, IStringLocalizer<TimeApprovalDisplayDriver> stringLocalizer)
    {
        _reader = reader;
        _localClock = localClock;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(TimeApproval approval, BuildDisplayContext context)
    {
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            if (context.Shape is Shape rowShape)
            {
                rowShape.Classes.Add("item");
                rowShape.Attributes["data-filter-value"] = approval.UserName?.ToLowerInvariant() ?? string.Empty;
            }

            return Combine(
                View("TimeApproval_Fields_SummaryAdmin", approval)
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
                View("TimeApproval_Tags_SummaryAdmin", approval)
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
                View("TimeApproval_Meta_SummaryAdmin", approval)
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Hours:5"),
                View("TimeApproval_Buttons_SummaryAdmin", approval).Location("Actions:5"),
                View("TimeApproval_ActionsMenu_SummaryAdmin", approval).Location("ActionsMenu:10"));
        }

        if (context.DisplayType != DetailAdmin)
        {
            return null;
        }

        var detail = await DetailAsync(approval);

        return Combine(
            View("TimeApprovalSummary_DetailAdmin", detail).Location(l => l.Zone("Content", "1").Card(_summarySource, "10")),
            View("TimeApprovalTime_DetailAdmin", detail).Location(l => l.Zone("Content", "2").Card(_timeSource, "20")),
            View("TimeApprovalHistory_DetailAdmin", detail).Location(l => l.Zone("Content", "3").Card(_historySource, "30")));
    }

    private async Task<TimeApprovalDetailViewModel> DetailAsync(TimeApproval approval)
    {
        var (days, _, _) = await _reader.ReadAsync(approval.UserId, approval.PeriodStart, approval.PeriodEnd, approval.TimeZoneId, approval.ItemId);
        var history = new List<(TimeApprovalChange, DateTime)>();

        foreach (var change in approval.History)
        {
            history.Add((change, await LocalAsync(change.Utc)));
        }

        return new TimeApprovalDetailViewModel
        {
            Approval = approval,
            Days = days,
            SubmittedLocal = approval.SubmittedUtc is { } submitted ? await LocalAsync(submitted) : null,
            DecidedLocal = approval.DecidedUtc is { } decided ? await LocalAsync(decided) : null,
            PostedLocal = approval.PostedUtc is { } posted ? await LocalAsync(posted) : null,
            History = history,
        };
    }

    private async Task<DateTime> LocalAsync(DateTime utc)
        => (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).DateTime;
}
