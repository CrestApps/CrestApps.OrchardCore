using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Contents;
using OrchardCore.Contents.Security;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Finds the content types whose items a user may list, so a picker or a search over several types shows what the content
/// list shows them. The right to list one type is enough for that type.
/// </summary>
public static class ListableContentTypes
{
    /// <summary>
    /// Gets those of some content types a user may list.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="user">The user.</param>
    /// <param name="contentTypes">The names of the content types.</param>
    /// <returns>The names of the types the user may list, in the order given.</returns>
    public static async Task<string[]> GetListableTypesAsync(this IAuthorizationService authorizationService, ClaimsPrincipal user, IEnumerable<string> contentTypes)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(contentTypes);

        var listable = new List<string>();

        foreach (var contentType in contentTypes)
        {
            if (await authorizationService.AuthorizeContentTypeAsync(user, CommonPermissions.ListContent, contentType))
            {
                listable.Add(contentType);
            }
        }

        return [.. listable];
    }
}
