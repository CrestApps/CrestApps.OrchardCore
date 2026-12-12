namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// A published version of a waiver document's text. A version never changes once published, so a signature always
/// names the exact text that was signed.
/// </summary>
public sealed class WaiverDocumentVersion
{
    /// <summary>
    /// Gets or sets the version number, from 1.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Gets or sets the text, as sanitized HTML.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets whether everyone who signed an earlier version must sign this one. When it is not set, a signature
    /// of an earlier version still counts.
    /// </summary>
    public bool RequiresResign { get; set; }

    /// <summary>
    /// Gets or sets what changed from the version before, for the people who manage the document.
    /// </summary>
    public string ChangeNote { get; set; }

    /// <summary>
    /// Gets or sets when it was published, in UTC.
    /// </summary>
    public DateTime PublishedUtc { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who published it.
    /// </summary>
    public string PublishedByUserId { get; set; }
}
