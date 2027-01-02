using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The document of a comparison that was signed off.
/// </summary>
public class MoodleDocumentViewModel
{
    /// <summary>
    /// Gets or sets the comparison.
    /// </summary>
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets what was signed.
    /// </summary>
    public MoodleSignOff SignOff { get; set; }

    /// <summary>
    /// Gets or sets what each kind is called.
    /// </summary>
    public IReadOnlyDictionary<string, string> Titles { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the names of the users in it.
    /// </summary>
    public IReadOnlyDictionary<string, string> UserNames { get; set; } = new Dictionary<string, string>();
}
