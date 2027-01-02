namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// Asks for the signature under a comparison.
/// </summary>
public class MoodleSignOffForm
{
    /// <summary>
    /// Gets or sets the comparison.
    /// </summary>
    public MoodleComparisonViewModel Comparison { get; set; }

    /// <summary>
    /// Gets or sets the name of the person who signs.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what they want to add.
    /// </summary>
    public string Note { get; set; }
}
