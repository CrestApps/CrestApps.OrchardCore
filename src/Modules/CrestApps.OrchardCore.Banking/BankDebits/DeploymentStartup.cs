using CrestApps.OrchardCore.Banking.BankDebits.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Exports the settings of bank debits.
/// </summary>
[Feature(BankDebitsConstants.Features.BankDebits)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<BankDebitSettingsDeploymentSource, BankDebitSettingsDeploymentStep>();
    }
}
