using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Roles;
using CrestApps.OrchardCore.AI.Agent.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the User Access Agent while the Users feature is on. The tools for two-factor sign-in, display names and avatars
/// join when their features are on. Roles, permissions, content owners and content access moved to the Roles Agent
/// (issue 1412, O2); the agent keeps listRoles as a supporting tool, because setUserRoles takes role names.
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
            agent.Description = S["Works with the site's user accounts: lists, finds and reads user accounts with their roles, creates a user (without a password), changes a user's user name, email, phone, time zone, culture, names, avatar and custom user settings, enables, disables, unlocks or deletes accounts and confirms their email, resets two-factor sign-in, the authenticator app and passkeys after a lost device, sets which roles a user has, explains why a user can or can't do something, and shows the signed-in user's own sign-in methods. It does not create or change roles, permissions or who owns or can see content (the Roles Agent does). Hand it any job about the site's users and user accounts. Pass the user names or emails and the role names the user gave."];
            agent.Instructions = """
                You work with the site's users, roles and permissions.
                - Find a user with listUsers or searchForUsers and read them with getUser before you change them (getUser also shows their custom user settings, time zone and culture).
                - saveUser without userId creates a user from userName and email; it never sets a password. Tell the user the new person sets one with Forgot password, or an administrator sets it on the Users page.
                - Change custom user settings with saveUserCustomSettings, sending only the parts and fields the job names.
                - To block someone, use setUserAccountState with disable rather than deleteUser, which can't be undone, unless the job says to delete.
                - For a lost phone or security key, resetUserSignInFactors switches off two-factor authentication, forgets the authenticator app and removes passkeys, as the job asks.
                - Get exact role names from listRoles before setUserRoles. Creating or changing roles and permissions belongs to the Roles Agent.
                - To find out why someone can or can't do something, such as edit a page, use explainUserAccess.
                - getMySignInMethods shows only the signed-in person's own sign-in methods.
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
                SaveUserCustomSettingsTool.TheName,
                GetMySignInMethodsTool.TheName);

            // setUserRoles takes role names; the role tools themselves are on the Roles Agent.
            agent.AddSupportingTools(ListRolesTool.TheName);
        });
    }
}
