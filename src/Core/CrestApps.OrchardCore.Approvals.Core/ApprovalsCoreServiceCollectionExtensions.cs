using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core.Handlers;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Approvals.Core;

/// <summary>
/// Registers the approval services.
/// </summary>
public static class ApprovalsCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the request store, the policies, the rules, who the approver rules name and who may open a request.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddApprovalsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCatalogs().AddCatalogManagers();
        services.AddSourceAccessService();
        services.TryAddScoped<IApprovalRequestStore, ApprovalRequestStore>();
        services.TryAddScoped<IApprovalRequestManager, ApprovalRequestManager>();
        services.TryAddScoped<ICatalogManager<ApprovalRequest>>(serviceProvider => serviceProvider.GetRequiredService<IApprovalRequestManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ApprovalRequest>, ApprovalRequestHandler>());
        services.TryAddScoped<IApproverDirectory, ApproverDirectory>();
        services.TryAddScoped<IApprovalTypeCatalog, ApprovalTypeCatalog>();
        services.TryAddScoped<IApprovalPolicyResolver, ApprovalPolicyResolver>();
        services.TryAddScoped<ApprovalInbox>();
        services.TryAddScoped<ApprovalRequestAccess>();
        services.AddApproverRuleProvider<PermissionApproverRuleProvider>();
        services.AddApproverRuleProvider<RoleApproverRuleProvider>();
        services.AddApproverRuleProvider<UsersApproverRuleProvider>();
        services.TryAddScoped<IApprovalCommitter, YesSqlApprovalCommitter>();
        services.TryAddScoped<IApprovalService, ApprovalService>();

        // Delegations, the policy simulation and the e-mailed decision links (WP01-T03). The feature that imports
        // delegations registers their rules (ApprovalDelegationHandler), so a recipe and the editor check the same set.
        services.TryAddScoped<IApprovalDelegationStore, ApprovalDelegationStore>();
        services.TryAddScoped<ICatalog<ApprovalDelegation>>(serviceProvider => serviceProvider.GetRequiredService<IApprovalDelegationStore>());
        services.TryAddScoped<ICatalogManager<ApprovalDelegation>, CatalogManager<ApprovalDelegation>>();
        services.TryAddScoped<IApprovalDelegationService, ApprovalDelegationService>();
        services.TryAddScoped<IApprovalPolicySimulator, ApprovalPolicySimulator>();
        services.AddSignedLinks();
        services.TryAddScoped<ApprovalDecisionLinks>();

        return services;
    }
}
