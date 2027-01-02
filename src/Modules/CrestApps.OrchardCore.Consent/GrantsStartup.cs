using CrestApps.OrchardCore.Consent.ContentTransfer;
using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.Consent.Deployments;
using CrestApps.OrchardCore.Consent.Drivers;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Migrations;
using CrestApps.OrchardCore.Consent.Recipes;
using CrestApps.OrchardCore.Consent.Services;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.Consent.ViewModels;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Consent;

/// <summary>
/// Registers the consents people gave, their screens and the card other modules show on a person's record.
/// </summary>
[Feature(ConsentConstants.Features.Grants)]
public sealed class GrantsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddConsentGrants();
        services
            .AddDataMigration<ConsentGrantMigrations>()
            .AddIndexProvider<ConsentGrantIndexProvider>()
            .AddDataMigration<ConsentChangeMigrations>()
            .AddIndexProvider<ConsentChangeRecordIndexProvider>()
            .AddIndexProvider<StopRequestIndexProvider>();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ConsentChangeWork.CollectionName));
        services.AddSingleton<IBackgroundTask, ConsentChangeBackgroundTask>();
        services.AddPersonalDataContributor<ConsentGrantPersonalDataContributor>();
        services.AddPersonalDataContributor<ConsentChangePersonalDataContributor>();
        services.AddScoped<ConsentGrantDescriptions>();
        services.AddPermissionProvider<ConsentPermissionsProvider>();
        services.AddNavigationProvider<ConsentGrantsAdminMenu>();
        services.AddNavigationProvider<StopRequestsAdminMenu>();
        services.AddDisplayDriver<StopRequest, StopRequestDisplayDriver>();
        services.AddDisplayDriver<ConsentGrant, ConsentGrantDisplayDriver>();
        services.AddDisplayDriver<ConsentGrantEditViewModel, ConsentGrantEditDisplayDriver>();
    }
}
