using System.Globalization;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.PersonalData;

/// <summary>
/// A person's time approvals in a personal data request: an export lists each period, its status, hours and history;
/// an erasure replaces their name on each approval and scrubs them from the decision note and the history. The period,
/// its hours and its status stay, because payroll and billing were worked out from them.
/// </summary>
internal sealed class TimeApprovalPersonalDataContributor : IPersonalDataContributor
{
    public const string TimeApprovalKind = "TimeApproval";

    // A privacy request reads at most this many approvals of a person.
    private const int MaxApprovals = 10_000;

    private readonly TimeApprovalStore _approvals;

    public TimeApprovalPersonalDataContributor(TimeApprovalStore approvals)
    {
        _approvals = approvals;
    }

    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var approval in await _approvals.ListByUsersAsync(context.Subject.UserIds, MaxApprovals, cancellationToken))
        {
            var start = approval.PeriodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var end = approval.PeriodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var record = context.Add(TimeApprovalKind, approval.ItemId, $"{start} - {end}", approval.CreatedUtc);

            record.Fields[nameof(TimeApproval.UserName)] = approval.UserName;
            record.Fields[nameof(TimeApproval.PeriodStart)] = start;
            record.Fields[nameof(TimeApproval.PeriodEnd)] = end;
            record.Fields[nameof(TimeApproval.Status)] = approval.Status.ToString();
            record.Fields[nameof(TimeApproval.TotalMinutes)] = approval.TotalMinutes.ToString(CultureInfo.InvariantCulture);
            record.Fields[nameof(TimeApproval.BillableMinutes)] = approval.BillableMinutes.ToString(CultureInfo.InvariantCulture);
            record.Fields[nameof(TimeApproval.SubmittedUtc)] = approval.SubmittedUtc?.ToString("O", CultureInfo.InvariantCulture);
            record.Fields[nameof(TimeApproval.DecidedUtc)] = approval.DecidedUtc?.ToString("O", CultureInfo.InvariantCulture);
            record.Fields[nameof(TimeApproval.DecidedBy)] = approval.DecidedBy;
            record.Fields[nameof(TimeApproval.DecisionNote)] = approval.DecisionNote;

            for (var index = 0; index < (approval.History?.Count ?? 0); index++)
            {
                var change = approval.History[index];
                var prefix = $"History{index + 1}.";

                record.Fields[prefix + nameof(TimeApprovalChange.Utc)] = change.Utc.ToString("O", CultureInfo.InvariantCulture);
                record.Fields[prefix + nameof(TimeApprovalChange.Action)] = change.Action;
                record.Fields[prefix + nameof(TimeApprovalChange.By)] = change.By;
                record.Fields[prefix + nameof(TimeApprovalChange.Note)] = change.Note;
            }
        }
    }

    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var approval in await _approvals.ListByUsersAsync(context.Subject.UserIds, MaxApprovals, cancellationToken))
        {
            approval.UserName = context.ReplaceName(approval.UserName);
            approval.SubmittedBy = ReplaceIfThem(approval.SubmittedBy, context);
            approval.DecisionNote = context.Scrub(approval.DecisionNote);

            foreach (var change in approval.History ?? [])
            {
                change.By = ReplaceIfThem(change.By, context);
                change.Note = context.Scrub(change.Note);
            }

            await _approvals.UpdateAsync(approval, cancellationToken);
            context.Result.Count(TimeApprovalKind);
        }
    }

    // The person's own name or id is replaced; a manager who decided keeps theirs.
    private static string ReplaceIfThem(string value, PersonalDataAnonymizeContext context)
        => !string.IsNullOrEmpty(value) && (context.Subject.IsUser(value) || context.Subject.Names.Contains(value, StringComparer.OrdinalIgnoreCase))
            ? context.ReplaceName(value)
            : context.Scrub(value);
}
