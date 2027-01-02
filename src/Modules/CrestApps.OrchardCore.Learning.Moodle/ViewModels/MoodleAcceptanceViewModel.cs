using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The page that asks why differences are accepted.
/// </summary>
public class MoodleAcceptanceViewModel
{
    /// <summary>
    /// Gets or sets the form.
    /// </summary>
    public MoodleAcceptanceForm Form { get; set; }

    /// <summary>
    /// Gets or sets the editor.
    /// </summary>
    public IShape Editor { get; set; }
}
