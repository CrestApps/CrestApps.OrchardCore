using CrestApps.OrchardCore.Checkout.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// Exports the payment protection settings with a deployment; Orchard Core's Settings recipe step imports them.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class PaymentProtectionDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddSiteSettingsPropertyDeploymentStep<PaymentProtectionSettings, PaymentProtectionDeploymentStartup>(
            S => S["Payment protection settings"],
            S => S["What the store does when card payments are declined across the store."]);
}
