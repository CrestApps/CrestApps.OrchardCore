using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The course backups of one Moodle site that were uploaded together, which runs read.
/// </summary>
public sealed class MoodleSource : CatalogItem
{
    /// <summary>
    /// Gets or sets the title, which is the address of the Moodle site until a person changes it.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the key of the Moodle site. It is empty until the first backup is read.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets the address of the Moodle site.
    /// </summary>
    public string WwwRoot { get; set; }

    /// <summary>
    /// Gets or sets the Moodle release.
    /// </summary>
    public string Release { get; set; }

    /// <summary>
    /// Gets or sets the backups.
    /// </summary>
    public IList<MoodleSourceFile> Files { get; set; } = [];

    /// <summary>
    /// Gets or sets the id of the user who made it.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when it was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when a backup was last added or removed.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the Moodle site as the ledger names it.
    /// </summary>
    /// <returns>The source system, or <see langword="null"/> before the first backup is read.</returns>
    public string GetSourceSystem()
        => string.IsNullOrEmpty(SiteKey) ? null : MoodleConstants.Importer + "/" + SiteKey;
}
