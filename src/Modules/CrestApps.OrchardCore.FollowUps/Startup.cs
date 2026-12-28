using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Drivers;
using CrestApps.OrchardCore.FollowUps.Handlers;
using CrestApps.OrchardCore.FollowUps.Migrations;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Navigation;
using CrestApps.OrchardCore.FollowUps.Recipes;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.FollowUps.Workflows;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Notifications;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Settings.Deployment;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.FollowUps;

/// <summary>
/// Registers the follow-ups queue and its background job, the settings, the list, the timeline, the permissions, how long
/// ended follow-ups are kept and what a personal data request finds in them.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(FollowUpsConstants.CollectionName));
        services.AddFollowUpsCore();
        services.TryAddScoped<FollowUpKindNames>();
        services.TryAddScoped<FollowUpUserNames>();
        services.TryAddScoped<FollowUpRecipientNames>();
        services.AddPermissionProvider<FollowUpsPermissionProvider>();
        services
            .AddIndexProvider<FollowUpIndexProvider>()
            .AddIndexProvider<FollowUpRequestedChangeIndexProvider>()
            .AddDataMigration<FollowUpsMigrations>();

        services.AddRetentionPolicy<FollowUpRetentionPolicy>();
        services.AddPersonalDataContributor<FollowUpPersonalDataContributor>();
        services.AddSiteDisplayDriver<FollowUpSettingsDisplayDriver>();
        services.AddSiteDisplayDriver<FollowUpRetentionSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(FollowUpsConstants.SettingsGroupId, FollowUpsPermissions.ManageFollowUpSettings);
        services.AddDisplayDriver<FollowUp, FollowUpDisplayDriver>();
        services.AddNavigationProvider<FollowUpsAdminMenu>();
        services.AddJob<FollowUpJob>(FollowUpJob.Name, FollowUpJob.Describe)
            .ReplaceBackgroundTask(FollowUpJob.Name, "CrestApps.OrchardCore.FollowUps.Services.FollowUpBackgroundTask");
    }
}

/// <summary>
/// A send window can use a Business Hours schedule when that feature is on.
/// </summary>
[RequireFeatures(BusinessHoursConstants.Features.BusinessHours)]
public sealed class BusinessHoursStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<FollowUpsUiOptions>(options => options.BusinessHoursEnabled = true);
}

/// <summary>
/// Removing a content item cancels its follow-ups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IContentHandler, FollowUpContentHandler>();
}

/// <summary>
/// A notification type per kind of follow-up.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddTransient<IConfigureOptions<NotificationTypeOptions>, FollowUpNotificationTypesConfiguration>();
}

/// <summary>
/// The Follow-up Due Event and the Schedule and Cancel Follow-up tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<FollowUpDueEvent, FollowUpDueEventDisplayDriver>();
        services.AddActivity<ScheduleFollowUpTask, FollowUpTaskDisplayDriver<ScheduleFollowUpTask>>();
        services.AddActivity<CancelFollowUpTask, FollowUpTaskDisplayDriver<CancelFollowUpTask>>();
        services.AddFollowUpObserver<FollowUpsWorkflowObserver>();
    }
}

/// <summary>
/// Describes the follow-up settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, FollowUpSettingsSchema>();
}

/// <summary>
/// Describes the follow-up workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<FollowUpDueEventSchema>()
            .AddWorkflowActivitySchema<ScheduleFollowUpTaskSchema>()
            .AddWorkflowActivitySchema<CancelFollowUpTaskSchema>();
}

/// <summary>
/// Exports the follow-up settings.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddSiteSettingsPropertyDeploymentStep<FollowUpSettings, DeploymentStartup>(
            S => S["Follow-up settings"],
            S => S["Whether each kind of follow-up is on, its schedule and its send window, and how long ended follow-ups are kept."]);
}
