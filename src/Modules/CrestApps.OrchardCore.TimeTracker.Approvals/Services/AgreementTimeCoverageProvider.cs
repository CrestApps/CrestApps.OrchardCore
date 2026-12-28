using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Approvals.Models;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The cover of time charged to an agreement, read from the agreement's kind and its
/// entitlement balances:
/// <list type="bullet">
/// <item>A fixed-price agreement covers all its time: its price is billed by its milestones.</item>
/// <item>An Unlimited entitlement covers all.</item>
/// <item>An Hours entitlement covers every entry that counts in its hours, in full, also past what is included: the
/// overage is billed by Agreement Billing, at the agreement's rate and once per closed period, never by posting. An entry
/// counts when a usage provider reported it (tickets, project tasks), or when Agreement Billing keeps it
/// (<see cref="IBillableCoverage"/>), such as time that waits for a renewal. Other time draws nothing, so it is billed.</item>
/// <item>A Money entitlement (a retainer) covers what its remaining amount buys at each entry's rate: an entry posted
/// before is covered as the balance counted it (<see cref="TimeAgreementUsageProvider"/> reports posted time as money);
/// an entry posted now draws what its period has left, in start order, or, once that closed, the period open now, which
/// is the one that counts it.</item>
/// <item>A per-incident agreement (an Incidents entitlement and nothing for time) covers all its time: the incident is
/// what is counted.</item>
/// <item>Otherwise (time and materials) none is covered.</item>
/// <item>Whatever this version covers, time its renewal counts in its hours is covered in full, such as time done after
/// this version's end and logged before the renewal was made: the renewal's hours pay for it.</item>
/// </list>
/// Time drawn from a retainer and posted before its period closed keeps the cover it was posted with.
/// </summary>
internal sealed class AgreementTimeCoverageProvider : ITimeChargeCoverageProvider
{
    private readonly IAgreementManager _agreements;
    private readonly IAgreementBalanceService _balances;
    private readonly IEnumerable<IBillableCoverage> _coverages;

    public AgreementTimeCoverageProvider(IAgreementManager agreements, IAgreementBalanceService balances, IEnumerable<IBillableCoverage> coverages)
    {
        _agreements = agreements;
        _balances = balances;
        _coverages = coverages;
    }

    public string RecordKind => AgreementsConstants.RecordKind;

    public async Task<TimeChargeCoverage> GetCoverageAsync(RecordRef chargedTo, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (chargedTo.IsEmpty || await _agreements.FindByIdAsync(chargedTo.Id, cancellationToken) is not { } agreement)
        {
            return null;
        }

        var coverage = new TimeChargeCoverage
        {
            RoundingMinutes = agreement.Hours?.RoundingMinutes ?? 0,
            Party = string.IsNullOrEmpty(agreement.AccountId) ? default : new RecordRef(PartyKinds.Account, agreement.AccountId),
            PartyName = agreement.Name,
        };

        // A fixed price is billed by its milestones; the time spent on it is not billed again.
        if (string.Equals(agreement.Kind, AgreementKinds.FixedPrice, StringComparison.Ordinal))
        {
            coverage.Kind = TimeCoverageKind.Unlimited;

            return coverage;
        }

        var balances = new List<EntitlementBalance>();

        foreach (var day in entries.Select(entry => TimeApprovalDays.DayOf(entry.StartUtc, agreement.TimeZoneId)).Distinct())
        {
            balances.AddRange(await _balances.GetEntitlementBalancesAsync(agreement, day, cancellationToken));
        }

        // What is logged for a period after it closed draws the one open now.
        if (balances.Exists(balance => balance.Periods.Any(period => period.ClosedPeriodId is not null)))
        {
            balances.AddRange(await _balances.GetEntitlementBalancesAsync(agreement, cancellationToken: cancellationToken));
        }

        if (balances.Any(balance => balance.Entitlement.Kind == EntitlementKind.Unlimited))
        {
            coverage.Kind = TimeCoverageKind.Unlimited;

            return coverage;
        }

        var hours = balances.Where(balance => balance.Entitlement.Kind == EntitlementKind.Hours).ToList();

        if (hours.Count > 0)
        {
            coverage.Kind = TimeCoverageKind.Hours;
            coverage.CoveredMinutes = await CoverHoursAsync(agreement, hours, entries, coverage.RoundingMinutes, cancellationToken);

            return coverage;
        }

        var money = balances.Where(balance => balance.Entitlement.Kind == EntitlementKind.Money).ToList();

        if (money.Count > 0)
        {
            coverage.Kind = TimeCoverageKind.Hours;

            var covered = CoverMoney(money, entries, coverage.RoundingMinutes, agreement.TimeZoneId);

            foreach (var (entryId, minutes) in await CoverKeptAsync(agreement, entries, coverage.RoundingMinutes, cancellationToken))
            {
                covered[entryId] = minutes;
            }

            coverage.CoveredMinutes = covered;

            return coverage;
        }

        // A per-incident agreement prices the incident, not the time spent on it.
        if (string.Equals(agreement.Kind, AgreementKinds.PerIncident, StringComparison.Ordinal)
            || balances.Any(balance => balance.Entitlement.Kind == EntitlementKind.Incidents))
        {
            coverage.Kind = TimeCoverageKind.Unlimited;

            return coverage;
        }

        var kept = await CoverKeptAsync(agreement, entries, coverage.RoundingMinutes, cancellationToken);

        coverage.Kind = kept.Count > 0 ? TimeCoverageKind.Hours : TimeCoverageKind.None;
        coverage.CoveredMinutes = kept;

        return coverage;
    }

    // The entries Agreement Billing keeps, in full: the hours of another version of the agreement count them.
    private async Task<Dictionary<string, int>> CoverKeptAsync(Agreement agreement, IReadOnlyList<TimeEntry> entries, int rounding, CancellationToken cancellationToken)
    {
        var covered = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            if (await IsKeptAsync(agreement, entry, cancellationToken))
            {
                covered[entry.ItemId] = TimeEntryPostingCalculator.RoundUp(TimeAgreementUsageProvider.MinutesOf(entry), rounding);
            }
        }

        return covered;
    }

    // An entry that counts in the hours is the agreement's, overage included: Agreement Billing bills that.
    private async Task<Dictionary<string, int>> CoverHoursAsync(Agreement agreement, List<EntitlementBalance> hours, IReadOnlyList<TimeEntry> entries, int rounding, CancellationToken cancellationToken)
    {
        var usage = hours
            .SelectMany(balance => balance.Periods)
            .SelectMany(period => period.Entries)
            .Where(counted => counted.Usage is not null && counted.Usage.Unit == AgreementUsageUnit.Minutes)
            .ToList();
        var covered = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            var isCounted = usage.Exists(counted => counted.Usage.StartUtc == entry.StartUtc
                && string.Equals(counted.Usage.UserId, entry.UserId, StringComparison.Ordinal)
                && string.Equals(counted.Usage.SourceRef, entry.SourceRef, StringComparison.Ordinal));

            covered[entry.ItemId] = isCounted || await IsKeptAsync(agreement, entry, cancellationToken)
                ? TimeEntryPostingCalculator.RoundUp(TimeAgreementUsageProvider.MinutesOf(entry), rounding)
                : 0;
        }

        return covered;
    }

    private async Task<bool> IsKeptAsync(Agreement agreement, TimeEntry entry, CancellationToken cancellationToken)
    {
        var candidate = new BillableCandidate
        {
            Source = TimeEntryPostingService.SourceType,
            Id = entry.ItemId,
            OriginId = entry.OriginId,
            Date = TimeApprovalDays.DayOf(entry.StartUtc, agreement.TimeZoneId),
            StartUtc = entry.StartUtc,
            LoggedUtc = entry.ReleasedUtc ?? entry.CreatedUtc,
            Kind = DocumentLineKind.Time,
            ChargedTo = entry.ChargedTo,
        };

        foreach (var coverage in _coverages)
        {
            if (await coverage.IsCoveredAsync(candidate, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    // What an entry was covered for when it was posted, or null for one that wasn't.
    private static int? PostedCover(TimeEntry entry, int rounding)
        => entry.ApprovalState == TimeEntryApprovalState.Posted && entry.TryGet<TimeEntryPosting>(out var posting)
            ? Math.Max(0, TimeEntryPostingCalculator.RoundUp(TimeAgreementUsageProvider.MinutesOf(entry), rounding) - posting.BilledMinutes)
            : null;

    // An entry the balance counts already (posted before) is covered for what it drew; the others draw what their period
    // has left, or the one open now when theirs closed, in start order, at their rate. Covered minutes are whole: what the
    // amount buys, rounded down.
    private static Dictionary<string, int> CoverMoney(List<EntitlementBalance> money, IReadOnlyList<TimeEntry> entries, int rounding, string timeZoneId)
    {
        var periods = money
            .Where(balance => balance.Current is not null)
            .GroupBy(balance => (balance.Entitlement.Id, balance.Current.Start))
            .Select(group => group.First())
            .ToList();
        var counted = periods
            .SelectMany(balance => balance.Current.Entries)
            .Where(entry => entry.Usage is not null && entry.Usage.Unit == AgreementUsageUnit.Money)
            .ToList();
        var closed = periods.Where(balance => balance.Current.ClosedPeriodId is not null).Select(balance => balance.Current).ToList();
        var left = periods.ToDictionary(balance => (balance.Entitlement.Id, balance.Current.Start), balance => Math.Max(0m, balance.Current.Left));
        var covered = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in entries.OrderBy(entry => entry.StartUtc).ThenBy(entry => entry.ItemId, StringComparer.Ordinal))
        {
            var rate = entry.TryGet<RateSnapshot>(out var snapshot) ? snapshot.BillRate : 0m;
            var minutes = TimeEntryPostingCalculator.RoundUp(TimeAgreementUsageProvider.MinutesOf(entry), rounding);

            if (rate <= 0m || minutes <= 0)
            {
                covered[entry.ItemId] = minutes;

                continue;
            }

            var sourceRef = TimeAgreementUsageProvider.SourceRefOf(entry);

            var day = TimeApprovalDays.DayOf(entry.StartUtc, timeZoneId);
            var isClosed = closed.Exists(period => period.Start <= day && day <= period.End);

            if (isClosed && PostedCover(entry, rounding) is { } kept)
            {
                covered[entry.ItemId] = kept;

                continue;
            }

            if (counted.FirstOrDefault(candidate => string.Equals(candidate.Usage.SourceRef, sourceRef, StringComparison.Ordinal)) is { } posted)
            {
                covered[entry.ItemId] = Math.Min(minutes, (int)Math.Floor(Math.Max(0m, posted.Counted - posted.Overage) * 60m / rate));

                continue;
            }

            var period = periods.FirstOrDefault(balance => balance.Current.ClosedPeriodId is null && (isClosed || balance.Current.Start <= day && (balance.Current.End is null || day <= balance.Current.End)));

            if (period is null)
            {
                covered[entry.ItemId] = 0;

                continue;
            }

            var key = (period.Entitlement.Id, period.Current.Start);
            var take = (int)Math.Min(minutes, Math.Floor(left[key] * 60m / rate));

            covered[entry.ItemId] = take;
            left[key] = Math.Max(0m, left[key] - (take * rate / 60m));
        }

        return covered;
    }
}
