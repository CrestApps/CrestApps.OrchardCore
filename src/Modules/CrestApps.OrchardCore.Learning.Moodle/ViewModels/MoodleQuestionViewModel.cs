using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// One question with its answer.
/// </summary>
public class MoodleQuestionViewModel
{
    /// <summary>
    /// Gets or sets the key of the question.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the answer.
    /// </summary>
    public string Answer { get; set; }

    /// <summary>
    /// Gets or sets whether the person confirmed an answer that needs it.
    /// </summary>
    public bool Confirmed { get; set; }

    /// <summary>
    /// Gets or sets the question.
    /// </summary>
    [BindNever]
    public MoodleMappingQuestion Question { get; set; }

    /// <summary>
    /// Gets or sets whether the answer is only proposed.
    /// </summary>
    [BindNever]
    public bool IsSuggestion { get; set; }

    /// <summary>
    /// Gets or sets whether a run that writes waits for this answer.
    /// </summary>
    [BindNever]
    public bool IsMissing { get; set; }
}
