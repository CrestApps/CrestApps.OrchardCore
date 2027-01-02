namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// Whether the package of a move can be read yet.
/// </summary>
public class MoodlePackageStateViewModel
{
    /// <summary>
    /// The package is being extracted.
    /// </summary>
    public const string Preparing = "Preparing";

    /// <summary>
    /// The package can be read.
    /// </summary>
    public const string Ready = "Ready";

    /// <summary>
    /// The package was refused.
    /// </summary>
    public const string Failed = "Failed";

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets why it was refused.
    /// </summary>
    public string Error { get; set; }
}
