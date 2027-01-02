namespace CrestApps.OrchardCore.SiteBackups.ViewModels;

/// <summary>
/// Where backups are kept, as the host's configuration says, and whether that works.
/// </summary>
public class SiteBackupsStateViewModel
{
    /// <summary>
    /// Gets or sets why no backup can be taken, in words, or <see langword="null"/>.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets the folder, or <see langword="null"/>.
    /// </summary>
    public string Folder { get; set; }
}
