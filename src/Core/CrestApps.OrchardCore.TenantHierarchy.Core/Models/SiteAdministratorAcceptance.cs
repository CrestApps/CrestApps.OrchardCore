using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Models;

/// <summary>
/// What came of using the link of an invitation.
/// </summary>
/// <param name="User">The administrator, or <see langword="null"/> when the link does not work (any more).</param>
/// <param name="Errors">What is wrong with the password. Empty when it was set.</param>
public sealed record SiteAdministratorAcceptance(User User, IReadOnlyList<string> Errors)
{
    /// <summary>
    /// Gets a value indicating whether the password was set.
    /// </summary>
    public bool Succeeded => User is not null && Errors.Count == 0;
}
