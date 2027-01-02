using System.Security.Claims;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// Helpers for kinds.
/// </summary>
public static class AISuggestionUsers
{
    /// <summary>
    /// Gets the id of a user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The id, or <see langword="null"/>.</returns>
    public static string IdOf(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier);
}
