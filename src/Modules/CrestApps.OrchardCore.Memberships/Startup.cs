using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Memberships.Deployments;
using CrestApps.OrchardCore.Memberships.Drivers;
using CrestApps.OrchardCore.Memberships.Handlers;
using CrestApps.OrchardCore.Memberships.Indexes;
using CrestApps.OrchardCore.Memberships.Jobs;
using CrestApps.OrchardCore.Memberships.Migrations;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Navigation;
using CrestApps.OrchardCore.Memberships.Recipes;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Notifications;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Memberships;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Memberships live in their own YesSql collection, which has to be declared to be stored.
        services.Configure<StoreCollectionOptions>(options =>
        {
            options.Collections.Add(MembershipsConstants.CollectionName);
            options.Collections.Add(MembershipsConstants.VisitsCollectionName);
        });
        services.AddDataMigration<MembershipMigrations>()
            .AddIndexProvider<MembershipIndexProvider>()
            .AddIndexProvider<MembershipPersonIndexProvider>()
            .AddIndexProvider<MembershipVisitIndexProvider>();
        services.AddScoped<IMembershipStore, MembershipStore>();
        services.AddScoped<IMembershipVisitStore, MembershipVisitStore>();
        services.AddScoped<MembershipCheckInService>();
        services.AddScoped<ICommercePersonalDataContributor, MembershipPersonalDataContributor>();
        services.AddScoped<MembershipService>();
        services.AddRoleGrants();
        services.AddScoped<IRoleGrantSource, MembershipRoleGrantSource>();
        services.AddScoped<IOrderEventHandler, MembershipOrderEventHandler>();
        services.AddScoped<ICartLineHandler, MembershipCartLineHandler>();
        services.AddJob<MembershipsJob>(MembershipsJob.Name, MembershipsJob.Describe)
            .ReplaceBackgroundTask(MembershipsJob.Name, "CrestApps.OrchardCore.Memberships.BackgroundTasks.MembershipsBackgroundTask");

        // The editor keeps the roles for whoever may not choose them; the handler refuses them on every other save.
        services.AddContentPart<MembershipPart>()
            .UseDisplayDriver<MembershipPartDisplayDriver>();
        services.AddProtectedPartHandler<MembershipPartRolesHandler>();
        services.AddDisplayDriver<Membership, MembershipDisplayDriver>();

        services.AddPermissionProvider<MembershipsPermissionProvider>();
        services.AddNavigationProvider<MembershipsAdminMenu>();
        services.AddNavigationProvider<MembershipsAccountMenu>();
        services.AddSiteDisplayDriver<MembershipSettingsDisplayDriver>();
        services.AddNavigationProvider<MembershipSettingsAdminMenu>();
        services.AddSiteSettingsPermission(MembershipsConstants.SettingsGroupId, MembershipsPermissions.ManageMemberships);

        services.AddRecipeExecutionStep<MembershipsStep>();
        services.AddScoped<IRecipeStep, MembershipsRecipeStepSchema>();
        services.AddDeployment<MembershipsDeploymentSource, MembershipsDeploymentStep, SummaryDeploymentStepDisplayDriver<MembershipsDeploymentStep>>();
        services.AddDeploymentStepSchema<MembershipsDeploymentStepSchema>();
        services.AddScoped<IContentSchemaDefinition, MembershipPartSchemaDefinition>();
        services.AddScoped<ISiteSettingsSchemaDefinition, MembershipSettingsSchema>();
    }
}

/// <summary>
/// With Notifications on, a membership's buyer hears when it is about to end, with a link to renew it.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class MembershipNotificationsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IMembershipObserver, MembershipRenewalNotifier>();
        services.AddNotificationType(
            MembershipsConstants.NotificationTypes.RenewalDue,
            LocalizationSource.Create<MembershipNotificationsStartup>("Membership renewals"),
            type => type.Description = LocalizationSource.Create<MembershipNotificationsStartup>("When one of your memberships is about to end."));
    }
}
