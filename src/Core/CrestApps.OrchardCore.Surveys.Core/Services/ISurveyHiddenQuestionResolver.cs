using CrestApps.OrchardCore.Surveys.Core.Logic;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Tells which questions of a response were hidden by logic, so scoring leaves them out of the most points (a locked
/// answer, checked with immediate feedback, still counts). The default hides nothing; the logic engine replaces it.
/// </summary>
public interface ISurveyHiddenQuestionResolver
{
    /// <summary>
    /// Gets the ids of the questions hidden for a response.
    /// </summary>
    /// <param name="definition">The definition of the response's version.</param>
    /// <param name="response">The response.</param>
    /// <returns>The question ids.</returns>
    IReadOnlySet<string> GetHiddenQuestionIds(SurveyDefinition definition, SurveyResponse response);

    /// <summary>
    /// Gets what logic hid for a response: its questions and, by question, its choices, so a scorer counts only the
    /// choices the respondent could pick. The default hides only the questions of <see cref="GetHiddenQuestionIds"/>.
    /// </summary>
    /// <param name="definition">The definition of the response's version.</param>
    /// <param name="response">The response.</param>
    /// <returns>The logic state.</returns>
    SurveyLogicState GetHiddenState(SurveyDefinition definition, SurveyResponse response)
    {
        var state = new SurveyLogicState();

        state.HiddenQuestionIds.UnionWith(GetHiddenQuestionIds(definition, response) ?? new HashSet<string>(StringComparer.Ordinal));

        return state;
    }

    /// <summary>
    /// Reads what the evaluation needs before it runs, such as the site's time zone that rules on the date or time read.
    /// </summary>
    /// <returns>A task.</returns>
    Task PrepareAsync()
        => Task.CompletedTask;
}
