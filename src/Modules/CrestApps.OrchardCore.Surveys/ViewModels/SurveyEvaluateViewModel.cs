using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.ViewModels;

/// <summary>
/// What the runner script gets when it asks what a page shows with the answers not yet posted. It is written as JSON.
/// </summary>
public class SurveyEvaluateViewModel
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyEvaluateViewModel"/> class.
    /// </summary>
    /// <param name="result">The evaluation.</param>
    /// <param name="sanitize">Sanitizes HTML.</param>
    public SurveyEvaluateViewModel(SurveyEvaluateResult result, Func<string, string> sanitize)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(sanitize);

        Ok = result.Succeeded;
        HiddenQuestionIds = result.HiddenQuestionIds;
        WithheldQuestionIds = result.WithheldQuestionIds;
        HiddenChoiceIds = result.HiddenChoiceIds;
        Texts = result.Texts.ToDictionary(pair => pair.Key, pair => SurveyPageViewBuilder.IsHtmlText(pair.Key) ? sanitize(pair.Value) : pair.Value, StringComparer.Ordinal);
        Errors = result.Errors;
    }

    /// <summary>
    /// Gets whether the page was evaluated.
    /// </summary>
    public bool Ok { get; }

    /// <summary>
    /// Gets the ids of the hidden questions.
    /// </summary>
    public IReadOnlyList<string> HiddenQuestionIds { get; }

    /// <summary>
    /// Gets the ids of the hidden questions whose answer rules read as withheld.
    /// </summary>
    public IReadOnlyList<string> WithheldQuestionIds { get; }

    /// <summary>
    /// Gets the ids of the hidden choices by question id.
    /// </summary>
    public IReadOnlyDictionary<string, List<string>> HiddenChoiceIds { get; }

    /// <summary>
    /// Gets the piped texts by key. A title and a description are HTML: they go out sanitized, as the page shows them. The
    /// other texts are plain.
    /// </summary>
    public IReadOnlyDictionary<string, string> Texts { get; }

    /// <summary>
    /// Gets the errors by question id, for answers that a save or a page post would refuse.
    /// </summary>
    public IReadOnlyDictionary<string, List<string>> Errors { get; }
}
