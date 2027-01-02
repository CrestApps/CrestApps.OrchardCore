using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Runtime;

// Works out what the current page shows with answers that are not posted yet.
public sealed partial class SurveyResponseService
{
    /// <inheritdoc />
    public async Task<SurveyEvaluateResult> EvaluateAsync(EvaluatePageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var stored = await FindForRespondentAsync(request.ResponseId, request.Identity, cancellationToken);

        if (stored is null)
        {
            return new SurveyEvaluateResult { Error = SurveyErrorCode.NotFound };
        }

        await _formulas.PrepareAsync();
        var survey = await _surveyStore.FindByIdAsync(stored.SurveyId, cancellationToken);
        var version = await _versions.GetAsync(survey, stored, cancellationToken);

        if (version?.Definition is null || stored.Status != SurveyResponseStatus.InProgress)
        {
            return new SurveyEvaluateResult { Error = SurveyErrorCode.InvalidState, Response = stored };
        }

        // The answers are applied to a copy: an evaluation never changes the stored response.
        var response = Clone(stored);
        var definition = version.Definition;
        var cacheKey = SurveyRuntimeVersions.CacheKey(version);

        await ReadScreenAsync(definition, version, response, request, SurveyAnswerReadMode.Draft, pendingFiles: null, cancellationToken);
        _formulas.ComputeVariables(definition, response, cacheKey);

        var state = _logic.Evaluate(definition, response, cacheKey);
        var page = _pageViews.Build(definition, response, state, response.CurrentPageId);
        var result = new SurveyEvaluateResult
        {
            Response = stored,
            HiddenQuestionIds = page.HiddenQuestionIds,
            WithheldQuestionIds = page.WithheldQuestionIds,
            HiddenChoiceIds = page.HiddenChoiceIds,
            Variables = new Dictionary<string, string>(response.Variables, StringComparer.Ordinal),

            // The answers a save or a page post would refuse because they'd take a locked answer off the path or hide
            // it, so the page can say so as the respondent changes them.
            Errors = (GuardsLocks(definition, stored) ? FindLockBreaks(definition, cacheKey, stored, response, SurveyPlanNavigator.QuestionsOf(response.Plan, response.CurrentPageId)) : null)
                ?? new Dictionary<string, List<string>>(StringComparer.Ordinal),
        };

        foreach (var question in page.Questions)
        {
            result.Texts["title:" + question.Id] = question.Title;
            result.Texts["description:" + question.Id] = question.Description;

            foreach (var choice in question.Choices)
            {
                result.Texts["choice:" + question.Id + ":" + choice.Id] = choice.Text;
            }
        }

        return result;
    }
}
