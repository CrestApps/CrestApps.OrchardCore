using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The cover of time charged to an agreement, read from the agreement's entitlement balances (plan M09 rules 4, 5 and 9):
/// the balance service rounds each entry by the agreement's rounding and counts the usage of the entitlement's period in
/// start order, so an entry's covered minutes are what it counted less its overage. An Unlimited entitlement covers all;
/// an agreement with no time entitlement (time and materials) covers none; billable time the agreement doesn't count,
/// such as a ticket marked no charge, is covered.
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
        var days = entries.Select(entry => TimeApprovalDays.DayOf(entry.StartUtc, agreement.TimeZoneId)).Distinct().ToList();
        var balances = new List<EntitlementBalance>();

        foreach (var day in days)
        {
            balances.AddRange(await _balances.GetEntitlementBalancesAsync(agreement, day, cancellationToken));
        }

        if (balances.Any(balance => balance.Entitlement.Kind == EntitlementKind.Unlimited))
        {
            coverage.Kind = TimeCoverageKind.Unlimited;

            return coverage;
        }

        var hours = balances.Where(balance => balance.Entitlement.Kind == EntitlementKind.Hours).ToList();

        if (hours.Count == 0)
        {
            coverage.Kind = TimeCoverageKind.None;

            return coverage;
        }

        coverage.Kind = TimeCoverageKind.Hours;

        var usage = hours
            .SelectMany(balance => balance.Periods)
            .SelectMany(period => period.Entries)
            .Where(counted => counted.Usage is not null)
            .ToList();
        var covered = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            var match = usage.FirstOrDefault(counted => counted.Usage.StartUtc == entry.StartUtc
                && string.Equals(counted.Usage.UserId, entry.UserId, StringComparison.Ordinal)
                && string.Equals(counted.Usage.SourceRef, entry.SourceRef, StringComparison.Ordinal));
            var minutes = entry.EndUtc is { } end ? (int)Math.Round((end - entry.StartUtc).TotalMinutes) : 0;
            var rounded = TimeEntryPostingCalculator.RoundUp(minutes, coverage.RoundingMinutes);

            // Time the agreement doesn't count is not billed under it.
            covered[entry.ItemId] = match is null
                ? rounded
                : (int)Math.Round(Math.Max(0m, match.Counted - match.Overage));
        }

        coverage.CoveredMinutes = covered;

        return coverage;
    }
}
