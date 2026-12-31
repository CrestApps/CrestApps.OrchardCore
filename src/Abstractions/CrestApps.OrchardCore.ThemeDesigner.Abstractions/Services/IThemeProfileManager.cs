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
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> CanDesignAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the profiles: the published one first, then by name.
    /// </summary>
    /// <param name="search">Text the name or description must contain, or <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeProfileSummary>> ListAsync(string search = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists a page of the profiles, in the order of <see cref="ListAsync"/>.
    /// </summary>
    /// <param name="search">Text the name or description must contain, or <see langword="null"/> for all.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return at most.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeListPage<ThemeProfileSummary>> ListPageAsync(string search, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the published profile without its items, or <see langword="null"/> when none is.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfileSummary> GetPublishedSummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a profile without its items, or <see langword="null"/>.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfileSummary> GetSummaryAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a copy of a profile, or <see langword="null"/>.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfile> GetAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a copy of the profile the user works on: the one they opened last, else the published one, else the one
    /// changed last. It is <see langword="null"/> when the site has no profile.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfile> GetCurrentAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a profile and makes it the one the user works on.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">What the profile is for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result, with the identifier of the profile.</returns>
    Task<ThemeDesignResult> CreateAsync(string name, string description, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a name for a profile without adding one.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="profileId">The profile that gets it, or <see langword="null"/> for a new one.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What is wrong with the name, or <see langword="null"/>.</returns>
    Task<string> CheckNameAsync(string name, string profileId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a profile with a copy of the items of another one.
    /// </summary>
    /// <param name="profileId">The identifier of the profile to copy.</param>
    /// <param name="name">The name of the copy.</param>
    /// <param name="description">What the copy is for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result, with the identifier of the copy.</returns>
    Task<ThemeDesignResult> DuplicateAsync(string profileId, string name, string description, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the name and description of a profile.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="name">The name.</param>
    /// <param name="description">What the profile is for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> UpdateAsync(string profileId, string name, string description, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a profile with its versions. The published one can't be deleted.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> DeleteAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a profile the one the user works on.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> SelectAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets which profile the user sees while browsing the site, as it is being worked on.
    /// </summary>
    /// <param name="profileId">The identifier of the profile, or <see langword="null"/> to see the published site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> SetPreviewAsync(string profileId, CancellationToken cancellationToken = default);
}
