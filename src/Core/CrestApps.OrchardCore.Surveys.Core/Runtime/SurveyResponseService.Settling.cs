using CrestApps.OrchardCore.Surveys.Core.Logic;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Runtime;

// Brings the answers of a response, what is calculated from them and what the logic hides in step.
public sealed partial class SurveyResponseService
{
    private SurveyLogicState Settle(SurveyDefinition definition, SurveyResponse response, string cacheKey)
    {
        _formulas.ComputeVariables(definition, response, cacheKey);

        var state = _logic.Evaluate(definition, response, cacheKey);

        // The answers of questions that are hidden now are dropped. The evaluation already resolves a chain of rules, but a
        // calculated variable reads the answers as they are, so dropping one can change the variable and hide more: this
        // goes on until no answer is hidden. Each pass drops an answer, which limits the passes.
        for (var passes = response.Answers.Count; passes >= 0; passes--)
        {
            DropHidden(response, state);
            _formulas.ComputeVariables(definition, response, cacheKey);

            // Computing keeps the answers of calculated questions in step with their values, so a hidden calculated
            // question gets its answer dropped once more.
            DropHidden(response, state);

            state = _logic.Evaluate(definition, response, cacheKey);

            if (!response.Answers.Any(pair => pair.Value?.CheckedUtc is null && IsHidden(state, pair.Key, pair.Value)))
            {
                break;
            }
        }

        return state;
    }

    // Drops the answers of the hidden questions, and the hidden choices picked in the others. An answer checked with
    // immediate feedback is locked and never dropped or changed, so hiding its question for a moment can't erase it to
    // answer again, or strip a wrong pick from it.
    private static void DropHidden(SurveyResponse response, SurveyLogicState state)
    {
        foreach (var (questionId, answer) in response.Answers.ToList())
        {
            if (answer?.CheckedUtc is not null)
            {
                continue;
            }

            if (state.HiddenQuestionIds.Contains(questionId))
            {
                response.Answers.Remove(questionId);
            }
            else if (state.HiddenChoiceIds.TryGetValue(questionId, out var hiddenChoices))
            {
                answer?.Values?.RemoveAll(hiddenChoices.Contains);
            }
        }
    }

    private static bool IsHidden(SurveyLogicState state, string questionId, SurveyAnswer answer)
        => state.HiddenQuestionIds.Contains(questionId)
            || (state.HiddenChoiceIds.TryGetValue(questionId, out var hiddenChoices) && answer?.Values?.Exists(hiddenChoices.Contains) == true);
}
