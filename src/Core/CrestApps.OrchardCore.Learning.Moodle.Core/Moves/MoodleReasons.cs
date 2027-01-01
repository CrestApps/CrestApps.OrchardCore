namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The codes that say why a record has its outcome. <see cref="MoodleLedgerText"/> makes a sentence of each.
/// </summary>
public static class MoodleReasons
{
    /// <summary>
    /// An error nobody foresaw. The value is the id the error is logged under.
    /// </summary>
    public const string Error = "Error";

    /// <summary>
    /// The record was deleted here after an earlier run carried it.
    /// </summary>
    public const string DeletedHere = "DeletedHere";

    /// <summary>
    /// The record changed here and in Moodle since an earlier run carried it.
    /// </summary>
    public const string ChangedHere = "ChangedHere";

    /// <summary>
    /// The run stopped because too many records failed. The values are how many failed and how many were looked at.
    /// </summary>
    public const string TooManyFailures = "TooManyFailures";

    /// <summary>
    /// The run stopped because the source was deleted or can't be read. The value is why.
    /// </summary>
    public const string SourceUnreadable = "SourceUnreadable";
}
