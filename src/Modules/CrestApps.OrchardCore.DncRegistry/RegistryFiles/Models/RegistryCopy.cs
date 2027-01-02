namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;

/// <summary>
/// The site's copy of one national do-not-call registry, built from the files uploaded for it.
/// </summary>
public sealed class RegistryCopy
{
    /// <summary>
    /// Gets or sets the country whose registry it is.
    /// </summary>
    public string Country { get; set; }

    /// <summary>
    /// Gets or sets the number its rows carry. A new full file is read beside the old copy under a number of its own.
    /// </summary>
    public long CopyNumber { get; set; }

    /// <summary>
    /// Gets or sets the day the newest file in it was downloaded.
    /// </summary>
    public DateOnly DownloadedOn { get; set; }

    /// <summary>
    /// Gets or sets the area codes it can answer for.
    /// </summary>
    public string[] AreaCodes { get; set; } = [];
}
