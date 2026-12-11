using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.TenantHierarchy.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// Adds the Tenant Hierarchy Agent to a parent tenant while the Parent Tenant and AI features are on. It works with the
/// parent's child tenants; the parent tenants themselves are managed from the Default tenant by the Parent Tenants Agent.
/// </summary>
[Feature(TenantHierarchyConstants.Features.Parent)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "tenant-hierarchy-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Tenant Hierarchy Agent"];
            agent.Description = S["Works with this parent tenant's child tenants: lists them, creates a child tenant and starts its setup, renames it, suspends, resumes or reloads it, retries a failed setup, turns its features on or off, decides which parent users and roles may enter it and with which child roles, and removes, restores or discards it; for the signed-in user, it lists the child tenants they may enter and ends their own child-tenant sessions. Hand it any job about child tenants, their features, who may enter them, or which ones the user can open. Pass the child tenant names or addresses, the setup recipe, the features, the user names, emails or roles, and the state the user asked for."];
            agent.Instructions = """
                You work with this parent tenant's child tenants.
                - Start with listChildTenants: every other child tenant tool needs the entry id it returns. Ask it for the limits and setup recipes before you create a child tenant with saveChildTenant.
                - Use saveChildTenant to create a child tenant or to change its name, slug or description. Use retryChildTenantSetup only on an entry in the Failed state, and discardChildTenant to clear away a failed setup or the entry of a tenant the platform removed or moved.
                - Call listChildTenantFeatures for the exact feature ids before setChildTenantFeatures; the child tenant must be running.
                - Read the current grants with listChildTenantAccessGrants before grantChildTenantAccess or revokeChildTenantAccess; it also lists the parent roles and child roles a grant can use.
                - removeChildTenant removes only a suspended child tenant and needs its exact display name as confirmation. restoreChildTenant cancels a pending removal during the grace period; the tenant stays suspended until changeChildTenantState resumes it.
                - listMyChildTenants and endMyChildTenantSessions act only for the signed-in user: the child tenants they may open now (with the link), and signing them out of every child tenant.
                """;

            agent.AddTools(
                ListChildTenantsTool.TheName,
                SaveChildTenantTool.TheName,
                ChangeChildTenantStateTool.TheName,
                RetryChildTenantSetupTool.TheName,
                ListChildTenantFeaturesTool.TheName,
                SetChildTenantFeaturesTool.TheName,
                ListChildTenantAccessGrantsTool.TheName,
                GrantChildTenantAccessTool.TheName,
                RevokeChildTenantAccessTool.TheName,
                RemoveChildTenantTool.TheName,
                RestoreChildTenantTool.TheName,
                DiscardChildTenantTool.TheName,
                ListMyChildTenantsTool.TheName,
                EndMyChildTenantSessionsTool.TheName);
        });
    }
}

/// <summary>
/// Adds the Parent Tenants Agent to the Default tenant while the Tenant Hierarchy Platform and AI features are on. It
/// works with the hierarchy as a whole: which tenants are parents, and which parent a child tenant belongs to.
/// </summary>
[Feature(TenantHierarchyConstants.Features.Platform)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class PlatformAIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "parent-tenants-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformAIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PlatformAIAgentStartup(IStringLocalizer<PlatformAIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Parent Tenants Agent"];
            agent.Description = S["Works with the tenant hierarchy from the Default tenant: shows the parent tenants with their children, orphaned children and the tenants that can become parents, makes a tenant a parent or changes its policy, suspends or resumes a parent with its children, turns a parent back into an ordinary tenant, removes a parent with all its children, and moves or detaches a child tenant. Hand it any job about parent tenants or which parent a child tenant belongs to. Pass the tenant names, slugs and display names, the policy, and the state the user asked for."];
            agent.Instructions = """
                You work with the tenant hierarchy from the Default tenant.
                - Start with getTenantHierarchyOverview: it shows the parents, their children, orphaned children and the tenants that can become parents. Pass a parent to get its policy and children.
                - saveParentTenant makes an ordinary tenant a parent or changes a parent's display name and policy. Making a parent changes the tenant's host and turns its Parent feature on.
                - unmakeParentTenant only works on a parent with no children left; move or detach them first with moveChildTenant or detachChildTenant.
                - removeParentTenant removes a suspended parent with all its child tenants and their data, and needs the parent's exact tenant name as confirmation. Suspend it first with changeParentTenantState.
                """;

            agent.AddTools(
                GetTenantHierarchyOverviewTool.TheName,
                SaveParentTenantTool.TheName,
                ChangeParentTenantStateTool.TheName,
                UnmakeParentTenantTool.TheName,
                RemoveParentTenantTool.TheName,
                MoveChildTenantTool.TheName,
                DetachChildTenantTool.TheName);
        });
    }
}
