using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The page that asks for the signature under a comparison.
/// </summary>
public class MoodleSignOffViewModel
{
    /// <summary>
    /// Gets or sets the form.
    /// </summary>
    public MoodleSignOffForm Form { get; set; }

    /// <summary>
    /// Gets or sets the editor.
    /// </summary>
    public IShape Editor { get; set; }
}
