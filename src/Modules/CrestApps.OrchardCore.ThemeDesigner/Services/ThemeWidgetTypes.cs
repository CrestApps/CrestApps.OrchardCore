using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

internal static class ThemeWidgetTypes
{
    /// <summary>
    /// Lists the types of widget someone may write content of, by name.
    /// </summary>
    public static async Task<IReadOnlyList<ContentTypeDefinition>> ListWidgetTypesAsync(this IContentDefinitionManager definitionManager, IAuthorizationService authorizationService, ClaimsPrincipal user)
    {
        var types = new List<ContentTypeDefinition>();

        foreach (var type in await definitionManager.ListTypeDefinitionsAsync())
        {
            if (type.StereotypeEquals("Widget") && await authorizationService.AuthorizeContentTypeAsync(user, CommonPermissions.EditContent, type))
            {
                types.Add(type);
            }
        }

        return [.. types.OrderBy(type => type.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }
}
