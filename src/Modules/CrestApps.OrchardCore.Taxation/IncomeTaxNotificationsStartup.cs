using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.BackgroundTasks;
using CrestApps.OrchardCore.Taxation.Deployments;
using CrestApps.OrchardCore.Taxation.Drivers;
using CrestApps.OrchardCore.Taxation.Migrations;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation;

/// <summary>
/// Tells who manages the income tax rules that some of them end soon, through Orchard Notifications.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTax)]
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class IncomeTaxNotificationsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddNotificationType(
            TaxationConstants.TaxRulesEndingNotificationType,
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxNotificationsStartup>("Income tax rules ending"),
            type => type.Description = global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxNotificationsStartup>("When income tax rules somebody needs end within 45 days and nothing follows them."));
        services.AddSingleton<IBackgroundTask, IncomeTaxRulesEndingBackgroundTask>();
    }
}
