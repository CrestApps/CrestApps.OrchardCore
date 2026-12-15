using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Roles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Roles Agent while the Roles feature is on: roles and their permissions, who owns a content item and which
/// roles may view it. It took these tools from the User Access Agent (issue 1412, O2), so that one keeps to user
/// accounts.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Roles)]
public sealed class RolesAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "roles-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RolesAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RolesAgentStartup(IStringLocalizer<RolesAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Roles Agent"];
            agent.Description = S["Works with the site's roles and permissions and with who may see or own content: lists the roles and the permissions the site has, reads a role with its direct and inherited permissions or compares two roles, creates, changes and deletes roles, changes who owns a content item, and reads and sets which roles may view an item. It does not change user accounts or which roles a user has. Hand it any job about roles, permissions, a content item's owner or which roles can see an item. Pass the role and permission names and the content item the user named."];
            agent.Instructions = """
                You work with the site's roles, permissions, content owners and content access.
                - Get exact role names from listRoles and permission names from listPermissions.
                - Read a role with getRole (its direct and inherited permissions, or how it compares with another role) before you change it with saveRole. saveRole sets the role's whole permission list: keep the permissions the job doesn't name.
                - Delete a role with deleteRole only when the job says so; users lose what it gave them.
                - Read who can see an item with getContentItemAccessRoles before you change it with setContentItemAccessRoles.
                - Change an item's owner with changeContentItemOwner only to the user the job names.
                """;

            agent.AddTools(
                ListRolesTool.TheName,
                GetRoleDetailsTool.TheName,
                ListPermissionsTool.TheName,
                SaveRoleTool.TheName,
                DeleteRoleTool.TheName,
                ChangeContentItemOwnerTool.TheName,
                "getContentItemAccessRoles",
                "setContentItemAccessRoles");

            agent.AddSupportingTools("searchForContentItems");
        });
    }
}
