using CrestApps.OrchardCore.ProfessionalServices.Drivers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices;

/// <summary>
/// The Billing card of Settings > Professional services, the default invoice grouping of billing review, when Invoicing Billing is enabled.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteDisplayDriver<ProfessionalServicesBillingSettingsDisplayDriver>();
    }
}
