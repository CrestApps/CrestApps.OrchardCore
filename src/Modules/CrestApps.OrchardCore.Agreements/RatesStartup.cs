using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// Registers agreements as a rate card scope, and keeps the work roles and rate cards coverage rules name from being
/// deleted.
/// </summary>
[RequireFeatures(RatesConstants.Features.Rates)]
public sealed class RatesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRateScope<AgreementRateScopeProvider>(RatesConstants.ScopeKinds.Agreement, LocalizationSource.Create<RatesStartup>("Agreement"), RateScopeOrders.Agreement);
        services.AddRateUsage<AgreementCoverageRateUsage>();
    }
}
