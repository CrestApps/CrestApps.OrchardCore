using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Business.StoreSetup;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Business;

/// <summary>
/// Registers what the training solution adds on top of the building blocks it turns on.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IStoreSetupStep, BrandSetupStep>();
}
