using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Taxation;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Customers;

/// <summary>
/// The setup guide's reminder to verify the tax numbers of business customers, when Taxation is enabled.
/// </summary>
[RequireFeatures(TaxationConstants.Feature.Taxation)]
public sealed class TaxationStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IStoreSetupStep, BusinessTaxNumbersSetupStep>();
}
