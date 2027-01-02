using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The page of the questions.
/// </summary>
public class MoodleQuestionsViewModel
{
    /// <summary>
    /// Gets or sets the source.
    /// </summary>
    public MoodleSource Source { get; set; }

    /// <summary>
    /// Gets or sets the saved version, or zero.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// Gets or sets how many questions there are.
    /// </summary>
    public int QuestionCount { get; set; }

    /// <summary>
    /// Gets or sets how many questions still need an answer.
    /// </summary>
    public int UnansweredCount { get; set; }

    /// <summary>
    /// Gets or sets the editor.
    /// </summary>
    public IShape Editor { get; set; }
}
