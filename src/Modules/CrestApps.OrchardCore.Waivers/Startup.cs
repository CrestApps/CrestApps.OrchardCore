using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Waivers.Core.Indexes;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Deployments;
using CrestApps.OrchardCore.Waivers.Drivers;
using CrestApps.OrchardCore.Waivers.Migrations;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Navigation;
using CrestApps.OrchardCore.Waivers.Recipes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Waivers;

/// <summary>
/// Waivers and consent forms: their store, admin pages, the pages where people sign, the recipe and deployment steps,
/// and the services other modules gate on.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(WaiversConstants.CollectionName));
        services.AddWaiversCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WaiverDocument>, WaiverDocumentHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WaiverSignature>, WaiverSignatureHandler>());
        services.AddPermissionProvider<WaiversPermissionsProvider>();
        services.AddIndexProvider<WaiverDocumentIndexProvider>();
        services.AddIndexProvider<WaiverSignatureIndexProvider>();
        services.AddDataMigration<WaiversMigrations>();
        services.AddDisplayDriver<WaiverDocument, WaiverDocumentDisplayDriver>();
        services.AddDisplayDriver<WaiverDocument, WaiverDocumentTextDisplayDriver>();
        services.AddDisplayDriver<WaiverSignature, WaiverSignatureDisplayDriver>();
        services.AddDisplayDriver<UserMenu, WaiversUserMenuDisplayDriver>();
        services.AddNavigationProvider<WaiversAdminMenu>();

        services.AddRecipeExecutionStep<WaiverDocumentsRecipeStep>();
        services.AddScoped<IRecipeStep, WaiverDocumentsRecipeStepSchema>();
        services.AddRecipeExecutionStep<WaiverSignaturesRecipeStep>();
        services.AddScoped<IRecipeStep, WaiverSignaturesRecipeStepSchema>();
        services.AddDeployment<WaiverDocumentsDeploymentSource, WaiverDocumentsDeploymentStep, WaiverDocumentsDeploymentStepDisplayDriver>();
        services.AddDeploymentStepSchema<WaiverDocumentsDeploymentStepSchema>();
        services.AddDeployment<WaiverSignaturesDeploymentSource, WaiverSignaturesDeploymentStep, WaiverSignaturesDeploymentStepDisplayDriver>();
        services.AddDeploymentStepSchema<WaiverSignaturesDeploymentStepSchema>();
    }
}

/// <summary>
/// Provides the waiver permissions. Every signed-in user may sign; administrators manage the documents and signatures.
/// </summary>
internal sealed class WaiversPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        WaiversPermissions.ManageWaivers,
        WaiversPermissions.ManageWaiverSignatures,
        WaiversPermissions.ViewWaiverSignatures,
        WaiversPermissions.SignWaivers,
    ];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Authenticated,
                Permissions = [WaiversPermissions.SignWaivers],
            },
        ];
}
