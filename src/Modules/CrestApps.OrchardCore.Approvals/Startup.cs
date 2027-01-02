using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core;
using CrestApps.OrchardCore.Approvals.Core.Handlers;
using CrestApps.OrchardCore.Approvals.Core.Indexes;
using CrestApps.OrchardCore.Approvals.Drivers;
using CrestApps.OrchardCore.Approvals.Indexes;
using CrestApps.OrchardCore.Approvals.Migrations;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Navigation;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Approvals.ViewModels;
using CrestApps.OrchardCore.Core.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Registers approval requests, policies and their admin pages.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ApprovalsConstants.CollectionName));
        services.AddDataMigration<ApprovalsFeatureDependenciesMigrations>();
        services.AddDataMigration<ApprovalsMigrations>()
            .AddIndexProvider<ApprovalRequestIndexProvider>()
            .AddIndexProvider<ApprovalDelegationIndexProvider>();

        services.AddApprovalsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ApprovalPolicy>, ApprovalPolicyHandler>());
        services.AddHttpContextAccessor();
        services.AddDisplayDriver<ApprovalPolicy, ApprovalPolicyDisplayDriver>();
        services.AddDisplayDriver<ApprovalPolicy, ApprovalPolicyConditionsDisplayDriver>();
        services.AddDisplayDriver<ApprovalRequest, ApprovalRequestDisplayDriver>();
        services.AddDisplayDriver<ApprovalDecideViewModel, ApprovalDecideDisplayDriver>();
        services.AddPermissionProvider<ApprovalsPermissionProvider>();
        services.AddNavigationProvider<ApprovalsAdminMenu>();

        // Delegations, the policy simulation and the Approvals settings, with the e-mailed decision links they govern.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ApprovalDelegation>, ApprovalDelegationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ApprovalDelegation>, ApprovalDelegationUsersHandler>());
        services.AddDisplayDriver<ApprovalDelegation, ApprovalDelegationDisplayDriver>();
        services.AddSiteDisplayDriver<ApprovalsSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ApprovalsConstants.SettingsGroupId, ApprovalsPermissions.ManageApprovalPolicies);
    }
}
