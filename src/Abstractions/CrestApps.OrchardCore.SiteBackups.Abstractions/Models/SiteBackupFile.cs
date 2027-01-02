namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// One file of a backup.
/// </summary>
public sealed class SiteBackupFile
{
    /// <summary>
    /// Gets or sets where it is in the site's folder, with forward slashes.
    /// </summary>
    public string Path { get; set; }

    /// <summary>
    /// Gets or sets its size in bytes.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of its content, in hexadecimal.
    /// </summary>
    public string Hash { get; set; }

    /// <summary>
    /// Gets or sets the name its content is kept under in the store. Files with the same content share it.
    /// </summary>
    public string Blob { get; set; }

    /// <summary>
    /// Gets or sets whether the store keeps the content compressed.
    /// </summary>
    public bool IsCompressed { get; set; }
}
