using System.Security.Claims;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Why a role can't be saved.
/// </summary>
public enum AIServiceIdentityRoleRefusal
{
    /// <summary>
    /// The role can be saved.
    /// </summary>
    None,

    /// <summary>
    /// The person may not choose the new role.
    /// </summary>
    RoleNotChoosable,

    /// <summary>
    /// The person changed the work that runs as a role they may not choose.
    /// </summary>
    WorkChangedUnderRole,
}

/// <summary>
/// What a save may do with the role a piece of AI work runs as.
/// </summary>
/// <param name="RoleName">The role to save: the new one when allowed, else the saved one.</param>
/// <param name="Refusal">Why the change is refused, or <see cref="AIServiceIdentityRoleRefusal.None"/>.</param>
public sealed record AIServiceIdentityRoleDecision(string RoleName, AIServiceIdentityRoleRefusal Refusal)
{
    /// <summary>
    /// Gets a value indicating whether the save may go ahead.
    /// </summary>
    public bool Allowed => Refusal == AIServiceIdentityRoleRefusal.None;
}

/// <summary>
/// The one rule every save path applies to the role AI work runs as (post-session tasks, workflow AI tasks, the MCP
/// server's settings key): the editors, the AI profiles API, the Profile Builder, the AI tools and template use.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Choosing a role needs every permission of it. Going back to the visitor is always allowed: it only takes access away.</item>
/// <item>Keeping a role chosen by someone with more access is allowed, but changing the work that runs as it (its
/// prompts, tasks, tools or key) is refused: the person would make the stronger role do what they wrote. They may set the
/// visitor, or a role they may choose, and then change the work.</item>
/// <item>A role that can no longer be used is not checked: it runs as the visitor anyway.</item>
/// </list>
/// Recipes and deployments don't apply this rule; they are trusted as whoever may run them.
/// </remarks>
public static class AIServiceIdentityRoleRules
{
    /// <summary>
    /// Decides what a save may do with the role.
    /// </summary>
    /// <param name="roles">The roles.</param>
    /// <param name="person">The person saving, or the caller of an AI tool.</param>
    /// <param name="savedRoleName">The saved role; <see langword="null"/> for the visitor or a new record.</param>
    /// <param name="newRoleName">The role the save asks for; <see langword="null"/> or empty for the visitor.</param>
    /// <param name="workChanged">Whether the save changes the work that runs as the role.</param>
    /// <returns>The decision.</returns>
    public static async Task<AIServiceIdentityRoleDecision> DecideAsync(
        AIServiceIdentityRoles roles,
        ClaimsPrincipal person,
        string savedRoleName,
        string newRoleName,
        bool workChanged)
    {
        ArgumentNullException.ThrowIfNull(roles);

        var saved = Normalize(savedRoleName);
        var requested = Normalize(newRoleName);

        if (!string.Equals(saved, requested, StringComparison.OrdinalIgnoreCase))
        {
            return requested is null || await roles.CanChooseAsync(person, requested)
                ? new AIServiceIdentityRoleDecision(requested, AIServiceIdentityRoleRefusal.None)
                : new AIServiceIdentityRoleDecision(saved, AIServiceIdentityRoleRefusal.RoleNotChoosable);
        }

        if (saved is not null &&
            workChanged &&
            await roles.IsUsableAsync(saved) &&
            !await roles.CanChooseAsync(person, saved))
        {
            return new AIServiceIdentityRoleDecision(saved, AIServiceIdentityRoleRefusal.WorkChangedUnderRole);
        }

        return new AIServiceIdentityRoleDecision(saved, AIServiceIdentityRoleRefusal.None);
    }

    /// <summary>
    /// Gets the message for a refusal.
    /// </summary>
    /// <param name="refusal">The refusal.</param>
    /// <param name="savedRoleName">The saved role.</param>
    /// <returns>The message, or <see langword="null"/> when nothing was refused.</returns>
    public static string GetMessage(AIServiceIdentityRoleRefusal refusal, string savedRoleName)
        => refusal switch
        {
            AIServiceIdentityRoleRefusal.RoleNotChoosable => "You can choose only a role whose every permission you hold. The Administrator role, and a role that holds the site owner permission or another security-critical permission, can't be chosen.",
            AIServiceIdentityRoleRefusal.WorkChangedUnderRole => $"This work runs as the role '{savedRoleName}', which you may not choose, so you can't change what it does. Set it to run as a visitor, or as a role you may choose, to change it.",
            _ => null,
        };

    private static string Normalize(string roleName)
        => string.IsNullOrWhiteSpace(roleName) ? null : roleName.Trim();
}
