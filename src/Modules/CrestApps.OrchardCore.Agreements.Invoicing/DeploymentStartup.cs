using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// Exports the settings with a deployment step; Orchard Core's <c>Settings</c> recipe step imports them. How an agreement
/// is collected travels with the agreement.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddSiteSettingsPropertyDeploymentStep<AgreementBillingSettings, DeploymentStartup>(
            S => S["Agreement billing settings"],
            S => S["How new agreements are collected, their payment term, and whether invoices are sent and unused days credited."]);
}
