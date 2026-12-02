using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Roles;
using CrestApps.OrchardCore.AI.Agent.Users;
using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the User Access Agent while the Users feature is on. The tools for roles, two-factor sign-in, display names,
/// avatars, content owners and content access join when their features are on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Users)]
public sealed class UserAccessAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "user-access-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserAccessAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public UserAccessAgentStartup(IStringLocalizer<UserAccessAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["User Access Agent"];
            agent.Description = S["Works with the site's user accounts, roles and permissions: lists, finds and reads user accounts with their roles, changes a user's user name, email, phone, names and avatar, enables, disables, unlocks or deletes accounts and confirms their email, resets two-factor sign-in, sets a user's roles, creates, changes and deletes roles and their permissions, explains why a user can or can't do something, changes who owns a content item, and sets which roles may view an item. Hand it any job about the site's users, user accounts, roles, permissions or who can see or edit content. Pass the user names or emails, the role and permission names, and the content item the user named."];
            agent.Instructions = """
                You work with the site's users, roles and permissions.
                - Find a user with listUsers or searchForUsers and read them with getUser before you change them. saveUser can't create a user or set a password.
                - To block someone, use setUserAccountState with disable rather than deleteUser, which can't be undone, unless the job says to delete.
                - Get exact role names from listRoles and permission names from listPermissions, and read a role with getRoleInfo before you change it with saveRole.
                - To find out why someone can or can't do something, such as edit a page, use explainUserAccess.
                - Read who can see an item with getContentItemAccessRoles before you change it with setContentItemAccessRoles.
                """;

            agent.AddTools(
                ListUsersTool.TheName,
                SearchForUsersTool.TheName,
                GetUserTool.TheName,
                SaveUserTool.TheName,
                SetUserAccountStateTool.TheName,
                SetUserRolesTool.TheName,
                ResetUserSignInFactorsTool.TheName,
                DeleteUserTool.TheName,
                ExplainUserAccessTool.TheName,
                "setUserDisplayName",
                "setUserAvatar",
                ListRolesTool.TheName,
                GetRoleTool.TheName,
                ListPermissionsTool.TheName,
                SaveRoleTool.TheName,
                DeleteRoleTool.TheName,
                ChangeContentItemOwnerTool.TheName,
                "getContentItemAccessRoles",
                "setContentItemAccessRoles");
        });
    }
}
