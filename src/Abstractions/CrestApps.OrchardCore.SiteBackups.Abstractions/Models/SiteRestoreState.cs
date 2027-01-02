namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// How the restores of a site stand.
/// </summary>
public sealed class SiteRestoreState
{
    /// <summary>
    /// Gets or sets the restore that waits or is being done, or <see langword="null"/>.
    /// </summary>
    public SiteRestore Open { get; set; }

    /// <summary>
    /// Gets or sets the newest restore that ended, or <see langword="null"/>. Trials don't count.
    /// </summary>
    public SiteRestore Newest { get; set; }
}
