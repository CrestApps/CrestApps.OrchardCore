using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The earlier versions of the live templates and site resources. Every publish records what it replaced and what it
/// made live. Every method checks the permission the item needs.
/// </summary>
public interface IThemeDesignHistory
{
    /// <summary>
    /// Gets a page of an item's versions, newest first, or <see langword="null"/> when the user may not manage it.
    /// </summary>
    /// <param name="kind">What the item is.</param>
    /// <param name="name">The template or resource name.</param>
    /// <param name="skip">How many versions to skip.</param>
    /// <param name="take">How many versions to return.</param>
    Task<ThemeDesignHistoryPage> ListAsync(ThemeDesignChangeKind kind, string name, int skip, int take);

    /// <summary>
    /// Gets a version with its content, or <see langword="null"/> when there is none or the user may not manage it.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    Task<ThemeDesignVersion> GetAsync(string versionId);

    /// <summary>
    /// Makes an earlier version live again, for everyone, after the same checks a publish makes. A version that says
    /// nothing was there removes the item. The user's draft is left as it is.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    Task<ThemeDesignResult> RestoreAsync(string versionId);

    /// <summary>
    /// Removes the live item, for everyone, so the theme's own file is used again. What was live stays in the history.
    /// </summary>
    /// <param name="kind">What the item is.</param>
    /// <param name="name">The template or resource name.</param>
    Task<ThemeDesignResult> RemoveAsync(ThemeDesignChangeKind kind, string name);
}
