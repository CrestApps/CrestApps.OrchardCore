namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// The signature under a comparison. It keeps what was signed, so the document stays as it was.
/// </summary>
public sealed class MoodleSignOff
{
    /// <summary>
    /// Gets or sets the comparison.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets the run that had brought the records.
    /// </summary>
    public string MoveRunId { get; set; }

    /// <summary>
    /// Gets or sets when the records had been brought.
    /// </summary>
    public DateTime? MovedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the comparison ended.
    /// </summary>
    public DateTime? ComparedUtc { get; set; }

    /// <summary>
    /// Gets or sets the address of the Moodle site.
    /// </summary>
    public string WwwRoot { get; set; }

    /// <summary>
    /// Gets or sets the release of Moodle.
    /// </summary>
    public string Release { get; set; }

    /// <summary>
    /// Gets or sets the backups that were compared.
    /// </summary>
    public IList<MoodleSignedBackup> Backups { get; set; } = [];

    /// <summary>
    /// Gets or sets the counts of each kind of record.
    /// </summary>
    public IList<MoodleComparisonCounts> Counts { get; set; } = [];

    /// <summary>
    /// Gets or sets the differences that were accepted, together by who accepted them and why.
    /// </summary>
    public IList<MoodleAcceptedGroup> Accepted { get; set; } = [];

    /// <summary>
    /// Gets or sets the name of the person who signed, as they wrote it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what they added.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who signed.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when it was signed.
    /// </summary>
    public DateTime SignedUtc { get; set; }
}
