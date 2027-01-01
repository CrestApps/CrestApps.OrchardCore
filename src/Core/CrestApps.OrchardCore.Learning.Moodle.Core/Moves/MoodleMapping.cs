using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// One saved version of the answers for a Moodle site. Saving answers makes a new version, so what a run used can always
/// be read, and the answers of a rehearsal are there when the site's final backups come.
/// </summary>
public sealed class MoodleMapping : CatalogItem
{
    /// <summary>
    /// Gets or sets the key of the Moodle site.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets the version, which begins at one for each site.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// Gets or sets the answers.
    /// </summary>
    public MoodleAnswers Answers { get; set; } = new();

    /// <summary>
    /// Gets or sets the id of the user who saved it.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when it was saved.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
