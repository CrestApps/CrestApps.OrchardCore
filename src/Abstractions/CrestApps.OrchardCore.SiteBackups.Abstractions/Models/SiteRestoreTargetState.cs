namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// What is left to do for a site after a restore.
/// </summary>
public sealed class SiteRestoreTargetState
{
    /// <summary>
    /// Gets or sets the UTC moment the site was restored to while its automatic work is on hold, or <see langword="null"/>.
    /// </summary>
    public DateTime? HeldSinceUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the site answers requests.
    /// </summary>
    public bool IsRunning { get; set; }

    /// <summary>
    /// Gets or sets the address of the site, or <see langword="null"/>.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets the copies that were kept, newest first.
    /// </summary>
    public IReadOnlyList<SiteKeptCopy> Kept { get; init; } = [];
}
