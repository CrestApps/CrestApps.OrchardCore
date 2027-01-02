using CrestApps.OrchardCore.ContentTransfer.Ledger;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// Asks why differences are accepted.
/// </summary>
public class MoodleAcceptanceForm
{
    /// <summary>
    /// Gets or sets the comparison.
    /// </summary>
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets the ticked records, or none for all that match.
    /// </summary>
    public IReadOnlyList<string> Keys { get; set; } = [];

    /// <summary>
    /// Gets or sets the kind of record the list was limited to.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the course the list was limited to.
    /// </summary>
    public string Course { get; set; }

    /// <summary>
    /// Gets or sets how many there are.
    /// </summary>
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets why they are accepted.
    /// </summary>
    public string Explanation { get; set; }
}
