using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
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
/// start order. Time no usage provider counts draws nothing, so it is not covered: it is billed.</item>
/// <item>A Money entitlement (a retainer) covers what its remaining amount buys at each entry's rate: an entry posted
/// before is covered as the balance counted it (<see cref="TimeAgreementUsageProvider"/> reports posted time as money);
/// an entry posted now draws what its period has left, in start order.</item>
/// <item>A per-incident agreement (an Incidents entitlement and nothing for time) covers all its time: the incident is
/// what is counted.</item>
/// <item>Otherwise (time and materials) none is covered.</item>
/// </list>
/// </summary>
internal sealed class AgreementTimeCoverageProvider : ITimeChargeCoverageProvider
{
    private readonly IAgreementManager _agreements;
    private readonly IAgreementBalanceService _balances;

    public AgreementTimeCoverageProvider(IAgreementManager agreements, IAgreementBalanceService balances)
    {
        _agreements = agreements;
        _balances = balances;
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

        if (balances.Any(balance => balance.Entitlement.Kind == EntitlementKind.Unlimited))
        {
            coverage.Kind = TimeCoverageKind.Unlimited;

            return coverage;
        }

        var hours = balances.Where(balance => balance.Entitlement.Kind == EntitlementKind.Hours).ToList();

        if (hours.Count > 0)
        {
            coverage.Kind = TimeCoverageKind.Hours;
            coverage.CoveredMinutes = CoverHours(hours, entries);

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
    private static Dictionary<string, int> CoverHours(List<EntitlementBalance> hours, IReadOnlyList<TimeEntry> entries)
    {
        var usage = hours
            .SelectMany(balance => balance.Periods)
            .SelectMany(period => period.Entries)
            .Where(counted => counted.Usage is not null && counted.Usage.Unit == AgreementUsageUnit.Minutes)
            .ToList();
        var covered = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            var match = usage.FirstOrDefault(counted => counted.Usage.StartUtc == entry.StartUtc
                && string.Equals(counted.Usage.UserId, entry.UserId, StringComparison.Ordinal)
                && string.Equals(counted.Usage.SourceRef, entry.SourceRef, StringComparison.Ordinal));

            covered[entry.ItemId] = match is null ? 0 : (int)Math.Round(Math.Max(0m, match.Counted - match.Overage));
        }

        return covered;
    }

    // An entry the balance counts already (posted before) is covered for what it drew; the others draw what their period
    // has left, in start order, at their rate. Covered minutes are whole: what the amount buys, rounded down.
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

            if (counted.FirstOrDefault(candidate => string.Equals(candidate.Usage.SourceRef, sourceRef, StringComparison.Ordinal)) is { } posted)
            {
                covered[entry.ItemId] = Math.Min(minutes, (int)Math.Floor(Math.Max(0m, posted.Counted - posted.Overage) * 60m / rate));

                continue;
            }

            var day = TimeApprovalDays.DayOf(entry.StartUtc, timeZoneId);
            var period = periods.FirstOrDefault(balance => balance.Current.Start <= day && (balance.Current.End is null || day <= balance.Current.End));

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
