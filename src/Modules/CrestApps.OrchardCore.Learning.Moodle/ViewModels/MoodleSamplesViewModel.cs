using CrestApps.OrchardCore.ContentTransfer.Ledger;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// Records picked at random, to look at by hand.
/// </summary>
public class MoodleSamplesViewModel
{
    /// <summary>
    /// Gets or sets the comparison.
    /// </summary>
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets the kind of record that is shown.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the kinds to choose from.
    /// </summary>
    public IReadOnlyList<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the records.
    /// </summary>
    public IReadOnlyList<MoodleSampleViewModel> Samples { get; set; } = [];
}
