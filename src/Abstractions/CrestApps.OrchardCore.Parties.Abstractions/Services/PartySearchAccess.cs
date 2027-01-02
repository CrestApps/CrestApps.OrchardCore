using System.Security.Claims;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Parties.Services;

/// <summary>
/// Decides which kinds of people and organizations a user may search.
/// </summary>
public static class PartySearchAccess
{
    /// <summary>
    /// Gets the kinds a user holds the search permission of. A kind that names no permission is searched by nobody.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="options">The kinds, with the permission to search each.</param>
    /// <param name="user">The user.</param>
    /// <param name="kinds">The kinds to look among.</param>
    /// <returns>The kinds the user may search, in the order given.</returns>
    public static async Task<List<string>> GetSearchableKindsAsync(this IAuthorizationService authorizationService, PartySourceOptions options, ClaimsPrincipal user, IEnumerable<string> kinds)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(kinds);

        var searchable = new List<string>();

        foreach (var kind in kinds)
        {
            if (options.Kinds.TryGetValue(kind, out var descriptor) &&
                descriptor.SearchPermission is not null &&
                await authorizationService.AuthorizeAsync(user, descriptor.SearchPermission))
            {
                searchable.Add(kind);
            }
        }

        return searchable;
    }
}
