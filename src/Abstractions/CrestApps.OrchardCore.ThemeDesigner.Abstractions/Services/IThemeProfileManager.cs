using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Manages the appearance profiles of the site, and which one the signed-in user works on and previews. Every method
/// checks what the user may do.
/// </summary>
public interface IThemeProfileManager
{
    /// <summary>
    /// Gets whether the user may change any kind of item.
    /// </summary>
    Task<bool> CanDesignAsync();

    /// <summary>
    /// Lists the profiles: the published one first, then by name.
    /// </summary>
    /// <param name="search">Text the name or description must contain, or <see langword="null"/> for all.</param>
    Task<IReadOnlyList<ThemeProfileSummary>> ListAsync(string search = null);

    /// <summary>
    /// Gets a profile without its items, or <see langword="null"/>.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    Task<ThemeProfileSummary> GetSummaryAsync(string profileId);

    /// <summary>
    /// Gets a copy of a profile, or <see langword="null"/>.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    Task<ThemeProfile> GetAsync(string profileId);

    /// <summary>
    /// Gets a copy of the profile the user works on: the one they opened last, else the published one, else the one
    /// changed last. It is <see langword="null"/> when the site has no profile.
    /// </summary>
    Task<ThemeProfile> GetCurrentAsync();

    /// <summary>
    /// Creates a profile and makes it the one the user works on.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">What the profile is for.</param>
    /// <returns>The result, with the identifier of the profile.</returns>
    Task<ThemeDesignResult> CreateAsync(string name, string description);

    /// <summary>
    /// Checks a name for a profile without adding one.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="profileId">The profile that gets it, or <see langword="null"/> for a new one.</param>
    /// <returns>What is wrong with the name, or <see langword="null"/>.</returns>
    Task<string> CheckNameAsync(string name, string profileId = null);

    /// <summary>
    /// Creates a profile with a copy of the items of another one.
    /// </summary>
    /// <param name="profileId">The identifier of the profile to copy.</param>
    /// <param name="name">The name of the copy.</param>
    /// <param name="description">What the copy is for.</param>
    /// <returns>The result, with the identifier of the copy.</returns>
    Task<ThemeDesignResult> DuplicateAsync(string profileId, string name, string description);

    /// <summary>
    /// Changes the name and description of a profile.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="name">The name.</param>
    /// <param name="description">What the profile is for.</param>
    Task<ThemeDesignResult> UpdateAsync(string profileId, string name, string description);

    /// <summary>
    /// Deletes a profile with its versions. The published one can't be deleted.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    Task<ThemeDesignResult> DeleteAsync(string profileId);

    /// <summary>
    /// Makes a profile the one the user works on.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    Task<ThemeDesignResult> SelectAsync(string profileId);

    /// <summary>
    /// Sets which profile the user sees while browsing the site, as it is being worked on.
    /// </summary>
    /// <param name="profileId">The identifier of the profile, or <see langword="null"/> to see the published site.</param>
    Task<ThemeDesignResult> SetPreviewAsync(string profileId);
}
