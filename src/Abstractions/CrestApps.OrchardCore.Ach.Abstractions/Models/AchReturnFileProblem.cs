using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// One thing wrong with a bank's return file. Its text is localized where it is shown.
/// </summary>
public sealed class AchReturnFileProblem
{
    /// <summary>
    /// Gets or sets what is wrong.
    /// </summary>
    public AchReturnFileProblemKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the number of the line of a short addenda, or of the batch of a batch's problem; 0 for a problem of
    /// the whole file.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Gets or sets how many batches or records the control counts, when a count does not match.
    /// </summary>
    public int Counted { get; set; }

    /// <summary>
    /// Gets or sets how many batches or records the batch or file holds, when a count does not match.
    /// </summary>
    public int Found { get; set; }

    /// <summary>
    /// Describes the problem.
    /// </summary>
    /// <param name="S">The localizer of the page.</param>
    /// <returns>The description.</returns>
    public LocalizedString Describe(IStringLocalizer S)
    {
        ArgumentNullException.ThrowIfNull(S);

        return Kind switch
        {
            AchReturnFileProblemKind.ShortAddenda => S["Line {0} is shorter than an addenda record.", Number],
            AchReturnFileProblemKind.MissingBatchControl => S["Batch {0} has no batch control record.", Number],
            AchReturnFileProblemKind.UnopenedBatch => S["The control of batch {0} closes a batch that was not opened.", Number],
            AchReturnFileProblemKind.BatchRecordCount => S["Batch {0} counts {1} entry and addenda records but holds {2}.", Number, Counted, Found],
            AchReturnFileProblemKind.FileBatchCount => S["The file control counts {0} batches but the file holds {1}.", Counted, Found],
            AchReturnFileProblemKind.FileRecordCount => S["The file control counts {0} entry and addenda records but the file holds {1}.", Counted, Found],
            _ => S["The file has no file control record."],
        };
    }
}
