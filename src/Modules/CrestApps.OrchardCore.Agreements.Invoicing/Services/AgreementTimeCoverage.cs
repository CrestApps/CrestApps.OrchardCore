using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Keeps time charged to an agreement's hours off other invoices: the agreement pays for it, and what goes past its hours
/// is billed once its period closes, or shown as not billed while they have no rate. Only time the agreement counts is
/// kept: done on a day of its term, once it is active, while it has hours.
/// </summary>
internal sealed class AgreementTimeCoverage : IBillableCoverage
{
    private readonly IServiceProvider _services;

    // Resolved when needed: agreements and invoices are built from each other's services.
    public AgreementTimeCoverage(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public async Task<bool> IsCoveredAsync(BillableCandidate candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        if (candidate.Kind != DocumentLineKind.Time
            || !string.Equals(candidate.ChargedTo.Kind, AgreementsConstants.RecordKind, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(candidate.ChargedTo.Id)
            || await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(candidate.ChargedTo.Id, cancellationToken) is not { } charged)
        {
            return false;
        }

        // Work done after an agreement's end counts in its renewal.
        var startUtc = candidate.StartUtc ?? AgreementPeriods.StartOfDayUtc(charged, candidate.Date);
        var agreement = await _services.GetRequiredService<IAgreementVersionService>().FindVersionAtAsync(charged.ItemId, startUtc, cancellationToken);

        return agreement is { Status: not AgreementStatus.Draft and not AgreementStatus.PendingSignature } && CountsHoursOn(agreement, AgreementPeriods.DayOf(agreement, startUtc));
    }

    // A period closed while the agreement had hours it no longer has counts the time done in it. A suspension changes
    // nothing: time done during one uses the hours all the same.
    private static bool CountsHoursOn(Agreement agreement, DateOnly day)
        => day >= agreement.StartDate
            && !(AgreementPeriods.LastDayOf(agreement) < day)
            && (AgreementBalanceService.EntitlementsOf(agreement).Any(entitlement => IsTime(entitlement.Kind) && !(entitlement.From > day))
                || (agreement.ClosedPeriods ?? []).Exists(period => IsTime(period.Kind) && period.Start <= day && period.End >= day));

    private static bool IsTime(EntitlementKind kind)
        => kind is EntitlementKind.Hours or EntitlementKind.Unlimited;
}
