namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// The codes that say what a comparison found. <see cref="MoodleComparisonText"/> makes a sentence of each.
/// </summary>
public static class MoodleComparisonReasons
{
    /// <summary>
    /// Gets the codes somebody has to look at.
    /// </summary>
    public static readonly IReadOnlyList<string> Open = [Different, Missing, NotMoved];

    /// <summary>
    /// The record here has the values of Moodle. They follow as field, value in Moodle and value here.
    /// </summary>
    public const string Same = nameof(Same);

    /// <summary>
    /// A value differs. All compared values follow as field, value in Moodle and value here.
    /// </summary>
    public const string Different = nameof(Different);

    /// <summary>
    /// A run brought the record, or should have, and it is not here.
    /// </summary>
    public const string Missing = nameof(Missing);

    /// <summary>
    /// No run has seen the record yet, such as one that is newer than the last run.
    /// </summary>
    public const string NotMoved = nameof(NotMoved);

    /// <summary>
    /// Somebody accepted the difference. The code it had comes first, then its values.
    /// </summary>
    public const string Accepted = nameof(Accepted);

    /// <summary>
    /// The person has several accounts in Moodle and one user here, which has the value of another account.
    /// </summary>
    public const string OtherAccount = nameof(OtherAccount);

    /// <summary>
    /// The file belongs to something that stays in Moodle, or to no text that came over.
    /// </summary>
    public const string FileNotMoved = nameof(FileNotMoved);
}
