using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// What a comparison with Moodle found.
/// </summary>
public class MoodleComparisonViewModel
{
    /// <summary>
    /// Gets or sets the comparison.
    /// </summary>
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets the backups it read, or <see langword="null"/> when they were deleted.
    /// </summary>
    public MoodleSource Source { get; set; }

    /// <summary>
    /// Gets or sets who started it.
    /// </summary>
    public string StartedBy { get; set; }

    /// <summary>
    /// Gets or sets the counts of each kind of record.
    /// </summary>
    public IReadOnlyList<MoodleComparisonCounts> Counts { get; set; } = [];

    /// <summary>
    /// Gets or sets what each kind is called.
    /// </summary>
    public IReadOnlyDictionary<string, string> Titles { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the signature under it, or <see langword="null"/>.
    /// </summary>
    public MoodleSignOff SignOff { get; set; }

    /// <summary>
    /// Gets or sets why it can't be signed off, or <see langword="null"/> when it can.
    /// </summary>
    public string SignOffError { get; set; }

    /// <summary>
    /// Gets or sets the sentence for why it can't be signed off.
    /// </summary>
    public string SignOffErrorText { get; set; }

    /// <summary>
    /// Gets how many differences somebody has to look at.
    /// </summary>
    public long OpenCount => Counts.Sum(counts => counts.Different + counts.Missing);

    /// <summary>
    /// Gets how many records could not be compared.
    /// </summary>
    public long FailedCount => Counts.Sum(counts => counts.Failed);

    /// <summary>
    /// Gets how many differences somebody accepted.
    /// </summary>
    public long AcceptedCount => Counts.Sum(counts => counts.Accepted);

    /// <summary>
    /// Gets how many records were compared.
    /// </summary>
    public long ComparedCount => Counts.Sum(counts => counts.Same + counts.Different + counts.Missing + counts.Accepted);
}
