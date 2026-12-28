using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Lists everything that changes how the site looks: the live templates and site resources, whoever added them, merged
/// with the signed-in user's draft.
/// </summary>
public interface IThemeDesignOverview
{
    /// <summary>
    /// Gets whether the signed-in user may change templates or site resources of any kind.
    /// </summary>
    Task<bool> CanDesignAsync();

    /// <summary>
    /// Gets the kinds of items the signed-in user can add now. Admin templates are left out while their feature is off.
    /// </summary>
    Task<IReadOnlyList<ThemeDesignChangeKind>> GetAddableKindsAsync();

    /// <summary>
    /// Lists the items the user may manage and the ones in their draft; the draft's come first.
    /// </summary>
    /// <param name="search">Text the name or description must contain, or <see langword="null"/> for every item.</param>
    /// <param name="type">The type to list, or <see langword="null"/> for every type.</param>
    /// <param name="show">Whether to list what is live, what the draft changes, or both.</param>
    Task<IReadOnlyList<ThemeDesignItem>> ListAsync(string search = null, ThemeDesignItemType? type = null, ThemeDesignItemShow show = ThemeDesignItemShow.All);
}
