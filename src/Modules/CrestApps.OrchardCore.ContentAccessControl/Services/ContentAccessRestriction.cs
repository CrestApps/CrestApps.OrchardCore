using CrestApps.OrchardCore.Roles.Core.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Reads the roles a content item is restricted to, for the authorization handler, the indexes, the sitemaps, the
/// search documents and the AI tools alike.
/// </summary>
internal static class ContentAccessRestriction
{
    /// <summary>
    /// Whether a content type restricts its items: a <see cref="RolePickerPart"/> on it has <c>Restrict content?</c> on.
    /// </summary>
    /// <param name="definition">The content type.</param>
    /// <returns>Whether it restricts its items.</returns>
    public static bool IsRestricted(ContentTypeDefinition definition)
        => definition?.Parts.Any(IsRestricting) == true;

    /// <summary>
    /// The names of the content types that restrict their items.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <returns>The names; empty when no type does.</returns>
    public static async Task<string[]> GetRestrictedTypesAsync(IContentDefinitionManager contentDefinitionManager)
    {
        ArgumentNullException.ThrowIfNull(contentDefinitionManager);

        return [.. (await contentDefinitionManager.ListTypeDefinitionsAsync()).Where(IsRestricted).Select(type => type.Name)];
    }

    /// <summary>
    /// The <see cref="RolePickerPart"/>s of a content type that have <c>Restrict content?</c> on. A Role Picker part is
    /// reusable, so a type can have several, each under its own name. Empty when the type restricts nothing.
    /// </summary>
    /// <param name="definition">The content type.</param>
    /// <returns>The restricting parts.</returns>
    public static IReadOnlyList<ContentTypePartDefinition> GetRestrictingParts(ContentTypeDefinition definition)
    {
        if (definition is null)
        {
            return [];
        }

        return definition.Parts.Where(IsRestricting).ToList();
    }

    /// <summary>
    /// The <see cref="RolePickerPart"/> of a content item for one part of its type, named or not, or
    /// <see langword="null"/> when the item has none.
    /// </summary>
    /// <param name="contentItem">The item.</param>
    /// <param name="partDefinition">The part of the item's type.</param>
    /// <returns>The part, or <see langword="null"/>.</returns>
    public static RolePickerPart GetPart(ContentItem contentItem, ContentTypePartDefinition partDefinition)
    {
        ArgumentNullException.ThrowIfNull(contentItem);
        ArgumentNullException.ThrowIfNull(partDefinition);

        return partDefinition.IsNamedPart()
            ? contentItem.Get<RolePickerPart>(partDefinition.Name)
            : contentItem.TryGet<RolePickerPart>(out var unnamed) ? unnamed : null;
    }

    /// <summary>
    /// The roles picked on an item, from every <see cref="RolePickerPart"/> of its type (named or not) that restricts
    /// content. Empty when none is picked: the item is open to everyone.
    /// </summary>
    /// <param name="definition">The item's content type.</param>
    /// <param name="contentItem">The item.</param>
    /// <returns>The role names.</returns>
    public static HashSet<string> GetRoleNames(ContentTypeDefinition definition, ContentItem contentItem)
    {
        var roleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (definition is null)
        {
            return roleNames;
        }

        // RolePickerPart is reusable by default. Look in the content type definition for the part.
        foreach (var partDefinition in definition.Parts.Where(IsRestricting))
        {
            var part = partDefinition.IsNamedPart()
                ? contentItem.Get<RolePickerPart>(partDefinition.Name)
                : contentItem.TryGet<RolePickerPart>(out var unnamed) ? unnamed : null;

            foreach (var roleName in part?.RoleNames ?? [])
            {
                if (!string.IsNullOrWhiteSpace(roleName))
                {
                    roleNames.Add(roleName);
                }
            }
        }

        return roleNames;
    }

    /// <summary>
    /// The roles picked on an item, read with its content type from the definition manager. Empty when none is picked or
    /// the type is unknown: the item is open to everyone.
    /// </summary>
    /// <param name="contentItem">The item.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <returns>The role names.</returns>
    public static async Task<HashSet<string>> GetRoleNamesAsync(ContentItem contentItem, IContentDefinitionManager contentDefinitionManager)
    {
        if (contentItem is null || contentDefinitionManager is null)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        return GetRoleNames(await contentDefinitionManager.GetTypeDefinitionAsync(contentItem.ContentType), contentItem);
    }

    /// <summary>
    /// The names of the parts of a content type that restrict its items, in the order of the type: what decides the
    /// roles each item is indexed with.
    /// </summary>
    /// <param name="definition">The content type, or <see langword="null"/>.</param>
    /// <returns>The part names; empty when the type doesn't restrict its items.</returns>
    public static string[] GetRestrictingPartNames(ContentTypeDefinition definition)
        => definition is null ? [] : [.. definition.Parts.Where(IsRestricting).Select(part => part.Name)];

    private static bool IsRestricting(ContentTypePartDefinition partDefinition)
        => partDefinition.PartDefinition?.Name == nameof(RolePickerPart)
            && partDefinition.GetSettings<RolePickerPartContentAccessControlSettings>().IsContentRestricted;
}
