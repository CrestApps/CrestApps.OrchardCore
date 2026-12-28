using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using OrchardCore;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Builds and reads the principals of Orchard Core's AI service identities. A service identity is a role: the principal
/// is marked as an AI service identity (CrestApps.Core's <see cref="AIServiceIdentity"/>) and names the role whose
/// permissions it holds, and <see cref="AIServiceIdentityPermissionHandler"/> grants exactly those, nothing else.
/// </summary>
public static class AIServiceIdentityPrincipals
{
    /// <summary>
    /// The claim that names the role whose permissions a service identity holds.
    /// </summary>
    public const string RoleClaimType = "crestapps:ai_service_role";

    /// <summary>
    /// The key in <see cref="AIServiceIdentityContext.Properties"/> of the role the caller asks for, for work whose
    /// settings name the role themselves, such as a workflow task or a settings key.
    /// </summary>
    public const string RoleNameProperty = "RoleName";

    /// <summary>
    /// Creates the principal of a service identity that acts as a role.
    /// </summary>
    /// <param name="kind">What the work is.</param>
    /// <param name="roleName">The role.</param>
    /// <returns>The principal.</returns>
    public static ClaimsPrincipal CreateRolePrincipal(AIServiceIdentityKind kind, string roleName)
    {
        ArgumentException.ThrowIfNullOrEmpty(roleName);

        return AIServiceIdentity.CreatePrincipal(
            $"AI service ({kind}) as {roleName}",
            [
                new Claim(ClaimTypes.Role, roleName),
                new Claim(RoleClaimType, roleName),
            ]);
    }

    /// <summary>
    /// Creates the identity a settings key adds to its client's principal when it acts as a visitor: the client holds
    /// only what the Anonymous role grants, even though the key let it in.
    /// </summary>
    /// <param name="name">The name of the key's client.</param>
    /// <returns>The identity.</returns>
    public static ClaimsIdentity CreateVisitorIdentity(string name)
        => new(
            [
                new Claim(AIServiceIdentity.ClaimType, string.IsNullOrEmpty(name) ? AIServiceIdentity.AuthenticationType : name),
                new Claim(RoleClaimType, OrchardCoreConstants.Roles.Anonymous),
            ],
            AIServiceIdentity.AuthenticationType);

    /// <summary>
    /// Gets every role whose permissions a principal holds as AI service identities of Orchard Core, such as the roles of
    /// a server API key.
    /// </summary>
    /// <param name="principal">The principal.</param>
    /// <returns>The roles; empty when the principal is not such a service identity.</returns>
    public static IReadOnlyList<string> GetGrantingRoles(ClaimsPrincipal principal)
    {
        if (principal is null)
        {
            return [];
        }

        return [.. principal.Identities
            .Where(IsGrantingIdentity)
            .Select(identity => identity.FindFirst(RoleClaimType).Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Gets the role whose permissions a principal holds when it is an AI service identity of Orchard Core.
    /// </summary>
    /// <param name="principal">The principal.</param>
    /// <returns>The role, or <see langword="null"/> when the principal is not such a service identity.</returns>
    public static string GetGrantingRole(ClaimsPrincipal principal)
    {
        if (principal is null)
        {
            return null;
        }

        return principal.Identities.FirstOrDefault(IsGrantingIdentity)?.FindFirst(RoleClaimType).Value;
    }

    private static bool IsGrantingIdentity(ClaimsIdentity identity)
        => identity.IsAuthenticated &&
            string.Equals(identity.AuthenticationType, AIServiceIdentity.AuthenticationType, StringComparison.Ordinal) &&
            identity.HasClaim(claim => string.Equals(claim.Type, AIServiceIdentity.ClaimType, StringComparison.Ordinal)) &&
            identity.FindFirst(RoleClaimType)?.Value is { Length: > 0 };
}
