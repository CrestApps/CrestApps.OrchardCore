using System.Globalization;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

/// <summary>
/// Starts the time approval events after each change is saved.
/// </summary>
internal sealed class TimeApprovalWorkflowObserver : ITimeApprovalObserver
{
    public Task OnChangedAsync(string action, TimeApproval approval, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);

        var input = new Dictionary<string, object>
        {
            ["ApprovalId"] = approval.ItemId,
            ["UserId"] = approval.UserId,
            ["UserName"] = approval.UserName,
            ["StaffMemberId"] = approval.StaffMemberId,
            ["PeriodStart"] = approval.PeriodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["PeriodEnd"] = approval.PeriodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["Status"] = approval.Status.ToString(),
            ["TotalMinutes"] = approval.TotalMinutes,
            ["BillableMinutes"] = approval.BillableMinutes,
            ["Action"] = action,
            ["Actor"] = actor,
        };
        var specific = action switch
        {
            TimeApprovalActions.Submitted => nameof(TimeApprovalSubmittedEvent),
            TimeApprovalActions.Approved => nameof(TimeApprovalApprovedEvent),
            TimeApprovalActions.Rejected => nameof(TimeApprovalRejectedEvent),
            TimeApprovalActions.Recalled => nameof(TimeApprovalRecalledEvent),
            TimeApprovalActions.Posted => nameof(TimeApprovalPostedEvent),
            _ => null,
        };
        var approvalId = approval.ItemId;

        ShellScope.AddDeferredTask(async scope =>
        {
            var workflows = scope.ServiceProvider.GetRequiredService<IWorkflowManager>();

            if (specific is not null)
            {
                await workflows.TriggerEventAsync(specific, input, approvalId);
            }

            await workflows.TriggerEventAsync(nameof(TimeApprovalChangedEvent), input, approvalId);
        });

        return Task.CompletedTask;
    }

    public Task OnEntryPostedAsync(TimeApproval approval, TimeEntry entry, int billedMinutes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);
        ArgumentNullException.ThrowIfNull(entry);

        var input = new Dictionary<string, object>
        {
            ["ApprovalId"] = approval.ItemId,
            ["EntryId"] = entry.ItemId,
            ["UserId"] = entry.UserId,
            ["StageId"] = entry.StageId,
            ["WorkRoleId"] = entry.WorkRoleId,
            ["ChargedTo"] = entry.ChargedTo.IsEmpty ? null : entry.ChargedTo.ToString(),
            ["BilledMinutes"] = billedMinutes,
            ["BillableItemId"] = entry.PostedBillableItemId,
        };
        var entryId = entry.ItemId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(TimeEntryPostedEvent), input, entryId));

        return Task.CompletedTask;
    }
}
