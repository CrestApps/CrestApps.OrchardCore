using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.AuditTrail;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.TimeTracker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Writes changes to work roles and rate cards to the Audit Trail.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, RatesAuditTrailEvents>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WorkRole>, WorkRoleAuditTrailHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RateCard>, RateCardAuditTrailHandler>());
    }
}
