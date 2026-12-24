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
/// The cover of time charged to an agreement (plan M09 rules 4, 5 and 9), read from the agreement's kind and its
/// entitlement balances:
/// <list type="bullet">
/// <item>A fixed-price agreement covers all its time: its price is billed by its milestones.</item>
/// <item>An Unlimited entitlement covers all.</item>
/// <item>An Hours entitlement covers what each entry counted less its overage, as the balance service counts the usage
/// the modules the time is logged on report (tickets, project tasks), each entry rounded by the agreement's rounding in
/// start order. Time no usage provider counts draws nothing, so it is not covered: it is billed. Time something else
/// bills (<see cref="IBillableCoverage"/>) is covered in full: with Agreement Billing on, the overage of a period is billed
/// once, at the agreement's rate, when the period closes.</item>
/// <item>A Money entitlement (a retainer) covers what its remaining amount buys at each entry's rate: an entry posted
/// before is covered as the balance counted it (<see cref="TimeAgreementUsageProvider"/> reports posted time as money);
/// an entry posted now draws what its period has left, in start order, or, once that closed, the period open now, which
/// is the one that counts it.</item>
/// <item>A per-incident agreement (an Incidents entitlement and nothing for time) covers all its time: the incident is
/// what is counted.</item>
/// <item>Otherwise (time and materials) none is covered.</item>
/// </list>
/// An entry posted before its period closed keeps the cover it was posted with.
/// </summary>
internal sealed class AgreementTimeCoverageProvider : ITimeChargeCoverageProvider
{
    private readonly IAgreementManager _agreements;
    private readonly IAgreementBalanceService _balances;
    private readonly IEnumerable<IBillableCoverage> _billedElsewhere;

    public AgreementTimeCoverageProvider(IAgreementManager agreements, IAgreementBalanceService balances, IEnumerable<IBillableCoverage> billedElsewhere)
    {
        _agreements = agreements;
        _balances = balances;
        _billedElsewhere = billedElsewhere;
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
            coverage.CoveredMinutes = CoverMoney(money, entries, coverage.RoundingMinutes, agreement.TimeZoneId);

            return coverage;
        }

        // A per-incident agreement prices the incident, not the time spent on it.
        coverage.Kind = string.Equals(agreement.Kind, AgreementKinds.PerIncident, StringComparison.Ordinal)
            || balances.Any(balance => balance.Entitlement.Kind == EntitlementKind.Incidents)
            ? TimeCoverageKind.Unlimited
            : TimeCoverageKind.None;

        return coverage;
    }

    // Each entry is covered for what the balance counted of it less its overage; an entry no provider counted, none.
    private async Task<Dictionary<string, int>> CoverHoursAsync(Agreement agreement, List<EntitlementBalance> hours, IReadOnlyList<TimeEntry> entries, int rounding, CancellationToken cancellationToken)
    {
        var usage = CoverOf(agreement, hours).Where(counted => counted.Usage?.Unit == AgreementUsageUnit.Minutes).ToList();
        var covered = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            var match = usage.FirstOrDefault(counted => counted.Usage.StartUtc == entry.StartUtc
                && string.Equals(counted.Usage.UserId, entry.UserId, StringComparison.Ordinal)
                && string.Equals(counted.Usage.SourceRef, entry.SourceRef, StringComparison.Ordinal));

            covered[entry.ItemId] = match.Usage is null
                ? 0
                : await IsBilledElsewhereAsync(entry, agreement.TimeZoneId, cancellationToken)
                    ? TimeEntryPostingCalculator.RoundUp(TimeAgreementUsageProvider.MinutesOf(entry), rounding)
                    : match.IsClosed && PostedCover(entry, rounding) is { } posted
                        ? posted
                        : (int)Math.Round(Math.Max(0m, match.Covered));
        }

        return covered;
    }

    // What the hours covered of each entry. A closed period keeps what it came to, not what each entry drew: its hours went
    // to the entries it counted, in start order. Those logged after it closed drew what the period after it gave late work.
    private static IEnumerable<(AgreementUsage Usage, decimal Covered, bool IsClosed)> CoverOf(Agreement agreement, List<EntitlementBalance> hours)
    {
        var periods = hours
            .SelectMany(balance => balance.Periods.Select(period => (balance.Entitlement.Id, Period: period)))
            .GroupBy(item => (item.Id, item.Period.Start))
            .Select(group => group.First())
            .ToList();

        foreach (var (entitlementId, period) in periods)
        {
            if (period.ClosedPeriodId is null)
            {
                foreach (var entry in period.Entries)
                {
                    yield return (entry.Usage, entry.Counted - entry.Overage, false);
                }

                continue;
            }

            var counted = agreement.ClosedPeriods?.Find(closed => string.Equals(closed.Id, period.ClosedPeriodId, StringComparison.Ordinal))?.Counted;
            var left = period.Used - period.Overage;
            var late = periods
                .Where(item => item.Id == entitlementId && item.Period.ClosedPeriodId is null)
                .SelectMany(item => item.Period.Entries)
                .Where(entry => entry.LateForPeriod == period.Start)
                .Sum(entry => entry.Counted - entry.Overage);

            foreach (var entry in period.Entries.OrderBy(entry => entry.Usage.StartUtc))
            {
                var isLate = counted is not null && !counted.Exists(item => string.Equals(item.Source, entry.Usage.Source, StringComparison.Ordinal) && string.Equals(item.EntryId, entry.Usage.EntryId, StringComparison.Ordinal));
                var take = Math.Clamp(isLate ? late : left, 0m, entry.Counted);

                if (isLate)
                {
                    late -= take;
                }
                else
                {
                    left -= take;
                }

                yield return (entry.Usage, take, true);
            }
        }
    }

    // What an entry was covered for when it was posted, or null for one that wasn't.
    private static int? PostedCover(TimeEntry entry, int rounding)
        => entry.ApprovalState == TimeEntryApprovalState.Posted && entry.TryGet<TimeEntryPosting>(out var posting)
            ? Math.Max(0, TimeEntryPostingCalculator.RoundUp(TimeAgreementUsageProvider.MinutesOf(entry), rounding) - posting.BilledMinutes)
            : null;

    private async Task<bool> IsBilledElsewhereAsync(TimeEntry entry, string timeZoneId, CancellationToken cancellationToken)
    {
        var candidate = new BillableCandidate
        {
            Source = TimeEntryPostingService.SourceType,
            Id = entry.ItemId,
            OriginId = entry.OriginId,
            Date = TimeApprovalDays.DayOf(entry.StartUtc, timeZoneId),
            StartUtc = entry.StartUtc,
            LoggedUtc = entry.ReleasedUtc ?? entry.CreatedUtc,
            Kind = DocumentLineKind.Time,
            ChargedTo = entry.ChargedTo,
        };

        foreach (var coverage in _billedElsewhere)
        {
            if (await coverage.IsCoveredAsync(candidate, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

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
