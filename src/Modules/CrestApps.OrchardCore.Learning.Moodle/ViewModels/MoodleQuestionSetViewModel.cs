namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The questions about one kind of thing.
/// </summary>
public class MoodleQuestionSetViewModel
{
    /// <summary>
    /// Gets or sets what the questions are for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the questions.
    /// </summary>
    public IList<MoodleQuestionViewModel> Questions { get; set; } = [];
}
