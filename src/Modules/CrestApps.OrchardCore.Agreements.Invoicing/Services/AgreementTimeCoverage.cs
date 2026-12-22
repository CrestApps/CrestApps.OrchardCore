using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Keeps time charged to an agreement's hours off other invoices: the agreement pays for it, and what goes past its hours
/// is billed once its period closes.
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

        return candidate.Kind == DocumentLineKind.Time
            && string.Equals(candidate.ChargedTo.Kind, AgreementsConstants.RecordKind, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(candidate.ChargedTo.Id)
            && await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(candidate.ChargedTo.Id, cancellationToken) is { } agreement
            && AgreementBalanceService.EntitlementsOf(agreement).Any(entitlement => entitlement.Kind is EntitlementKind.Hours or EntitlementKind.Unlimited);
    }
}
