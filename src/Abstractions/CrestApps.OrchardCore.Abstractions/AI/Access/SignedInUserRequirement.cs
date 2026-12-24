using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.Access;

/// <summary>
/// The requirement that the caller is a user who signed in, not a visitor, an API key or another application.
/// </summary>
public sealed class SignedInUserRequirement : IAuthorizationRequirement
{
    private SignedInUserRequirement()
    {
    }

    /// <summary>
    /// Gets the requirement.
    /// </summary>
    public static SignedInUserRequirement Instance { get; } = new();

    /// <summary>
    /// Returns what the requirement asks for, for logs and for the list of tools and their rules.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return "Signed-in user";
    }
}
