using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Reads how much of the time charged to an agreement it covers, from its entitlement balances, and gives the
/// agreement's profitability what the time cost.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeChargeCoverageProvider, AgreementTimeCoverageProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementUsageProvider, TimeAgreementUsageProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementProfitabilitySource, TimeAgreementProfitabilitySource>());

        // Posting draws retainers by the time it bills, so agreements may have them.
        services.AddAgreementBilling(options => options.MoneyEntitlements = true);
    }
}
