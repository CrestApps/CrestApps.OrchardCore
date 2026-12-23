using CrestApps.OrchardCore.Plaid.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.Plaid;

/// <summary>
/// Exports the Plaid Transfer settings with a deployment.
/// </summary>
[Feature(PlaidConstants.Features.Transfer)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TransferDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteSettingsPropertyDeploymentStep<PlaidTransferSettings, TransferDeploymentStartup>(
            S => S["Plaid Transfer settings"],
            S => S["How bank payments are sent with Plaid Transfer: same-day ACH, accounts entered by number, the ledger and how early."]);
    }
}
