using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Draws a retainer with the time posted under it (plan M09 C): for an agreement with a Money entitlement, each posted
/// entry charged to it is reported as money, its minutes (rounded by the agreement's rounding) at the bill rate of its
/// rate snapshot, on its start. The balance then draws the entitlement in start order and the rest is overage, which
/// posting billed. Time not posted yet, work order labor and time an invoice bills by hand draw nothing.
/// </summary>
internal sealed class TimeAgreementUsageProvider : IAgreementUsageProvider
{
    /// <summary>
    /// The prefix of the source ref of the usage of an entry.
    /// </summary>
    public const string SourceRefPrefix = TimeTrackerConstants.EntryRecordKind + ":";

    private readonly Lazy<ITimeTrackerService> _tracker;
    private readonly Lazy<IAgreementVersionService> _versions;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeAgreementUsageProvider"/> class. The time tracker is resolved
    /// when usage is read, not here: the tracker's charge resolvers read agreement coverage, which reads every usage
    /// provider, so taking the tracker in the constructor makes a dependency cycle that never resolves.
    /// </summary>
    public TimeAgreementUsageProvider(Lazy<ITimeTrackerService> tracker, Lazy<IAgreementVersionService> versions)
    {
        _tracker = tracker;
        _versions = versions;
    }

    public string Name => "Time";

    public async Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Entitlements?.FirstOrDefault(entitlement => entitlement.Kind == EntitlementKind.Money) is not { } money)
        {
            return [];
        }

        var tracker = _tracker.Value;
        var entries = new List<TimeEntry>();

        // Time logged after an earlier version ended was charged to that version; done in this one's days, it counts here.
        foreach (var id in await _versions.Value.ListIdsAsync(agreement, cancellationToken))
        {
            entries.AddRange(await tracker.ListAsync(new TimeEntryQuery
            {
                ChargedTo = new RecordRef(AgreementsConstants.RecordKind, id),
                ApprovalState = TimeEntryApprovalState.Posted,
                FromUtc = fromUtc,
                ToUtc = toUtc,
            }, cancellationToken));
        }

        var rounding = agreement.Hours?.RoundingMinutes ?? 0;
        var usage = new List<AgreementUsage>();

        foreach (var entry in entries)
        {
            if (entry.StartUtc < fromUtc
                || entry.StartUtc >= toUtc
                || !string.IsNullOrEmpty(entry.BilledInvoiceId)
                || TimeEntryPostingService.IsWorkOrder(entry)
                || !entry.TryGet<RateSnapshot>(out var snapshot)
                || snapshot.BillRate <= 0m)
            {
                continue;
            }

            var minutes = TimeEntryPostingCalculator.RoundUp(MinutesOf(entry), rounding);

            if (minutes <= 0)
            {
                continue;
            }

            usage.Add(new AgreementUsage
            {
                Source = Name,
                EntryId = entry.ItemId,
                SourceRef = SourceRefOf(entry),
                Description = entry.Note,
                UserId = entry.UserId,
                UserName = entry.UserName,
                StartUtc = entry.StartUtc,
                Unit = AgreementUsageUnit.Money,
                Quantity = CurrencyScale.Round(minutes * snapshot.BillRate / 60m, snapshot.Currency),
                Currency = snapshot.Currency,
                EntitlementId = money.Id,
            });
        }

        return usage;
    }

    /// <summary>
    /// Gets the source ref of the usage of an entry.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The source ref.</returns>
    public static string SourceRefOf(TimeEntry entry)
        => SourceRefPrefix + entry.ItemId;

    /// <summary>
    /// Gets the minutes of an ended entry, rounded to the nearest minute.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The minutes, 0 for an entry still running.</returns>
    public static int MinutesOf(TimeEntry entry)
        => entry.EndUtc is { } end ? (int)Math.Round((end - entry.StartUtc).TotalMinutes) : 0;
}
