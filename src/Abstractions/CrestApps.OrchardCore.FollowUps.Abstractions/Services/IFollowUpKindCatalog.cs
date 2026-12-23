using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// The registered kinds of follow-up and the site's settings of each.
/// </summary>
public interface IFollowUpKindCatalog
{
    /// <summary>
    /// Lists the registered kinds, by display name.
    /// </summary>
    /// <returns>The kinds.</returns>
    IReadOnlyList<FollowUpKind> List();

    /// <summary>
    /// Finds a kind by name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The kind, or <see langword="null"/> when no module registers it.</returns>
    FollowUpKind Find(string name);

    /// <summary>
    /// Gets the settings of a kind in effect: the site's, or the kind's defaults when the site has none.
    /// </summary>
    /// <param name="name">The kind's name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The settings, or <see langword="null"/> when no module registers the kind.</returns>
    Task<FollowUpKindSettings> GetSettingsAsync(string name, CancellationToken cancellationToken = default);
}
