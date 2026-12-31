namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Reads and changes the zones widgets can go in, for the page that manages them.
/// </summary>
public interface IThemeZones
{
    /// <summary>
    /// Gets the site's list of zones, the one Orchard Core's 'Zones' page also shows.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<string>> GetSiteListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the site's list of zones, unless a widget would lose its zone. The site's own widgets count
    /// too, because Orchard Core's page doesn't show those in a zone that isn't on the list.
    /// </summary>
    /// <param name="zones">The zones.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why the list isn't changed, or nothing when it is.</returns>
    Task<IReadOnlyList<string>> SaveSiteListAsync(IEnumerable<string> zones, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the zones the layout renders, or none when it can't be read.
    /// </summary>
    /// <param name="profile">The items of the profile, or an empty one for the layout of the site itself.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<string>> FindInLayoutAsync(ThemeProfileContent profile, CancellationToken cancellationToken = default);
}
