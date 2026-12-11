using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Voids or deletes chosen responses of a survey as the bulk action of its responses page does, through
/// <see cref="SurveyResponseList.RemoveAsync"/>: it needs the right to delete the survey's responses, takes at most a page
/// of responses, and leaves alone the user's own responses and those carrying a grade the user may not change.
/// </summary>
public abstract class RemoveSurveyResponsesToolBase : SurveyResponsesToolBase
{
    /// <summary>
    /// Gets how the responses are removed.
    /// </summary>
    protected abstract SurveyResponseRemovalKind Kind { get; }

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var refused = Kind == SurveyResponseRemovalKind.Void ? "Nothing was voided" : "Nothing was deleted";
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.DeleteResponses, refused, cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var ids = ReadStrings(arguments, "responseIds");

        if (ids.Count == 0)
        {
            return $"{refused}: give the ids of the responses (find them with {SurveysAIConstants.Tools.ListSurveyResponses}).";
        }

        if (ids.Count > SurveysConstants.PageSize)
        {
            return $"{refused}: give at most {SurveysConstants.PageSize} responses at a time.";
        }

        var reason = Read(arguments, "reason");

        if (Kind == SurveyResponseRemovalKind.Void && reason is null)
        {
            return $"{refused}: say why the responses are voided.";
        }

        var result = await services.GetRequiredService<SurveyResponseList>().RemoveAsync(user, survey, ids, Kind, reason, cancellationToken);
        var untouched = ids.Except(result.Done).Except(result.Refused).Except(result.NotFound).Except(result.Failed).ToList();

        return Json(new
        {
            survey = survey.Name,
            voided = Kind == SurveyResponseRemovalKind.Void ? result.Done : null,
            deleted = Kind == SurveyResponseRemovalKind.Delete ? result.Done : null,
            leftAsTheyWere = result.Refused.Count == 0 ? null : result.Refused,
            notResponsesOfThisSurvey = result.NotFound.Count == 0 ? null : result.NotFound,
            failed = result.Failed.Count == 0 ? null : result.Failed,
            notTried = result.Busy && untouched.Count > 0 ? untouched : null,
            note = string.Join(" ", new[]
            {
                result.Refused.Count > 0 ? "The responses in leftAsTheyWere are the user's own, or carry a grade the user isn't allowed to change: someone else must remove them." : null,
                result.Busy ? "A response was being changed elsewhere, so the rest were left as they were. Try them again." : null,
            }.Where(text => text is not null)) is { Length: > 0 } note ? note : null,
        });
    }
}

/// <summary>
/// Voids chosen responses of a survey with a reason, so they stop counting in results, limits and grades.
/// </summary>
public sealed class VoidSurveyResponseTool : RemoveSurveyResponsesToolBase
{
    private static readonly System.Text.Json.JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "responseIds": { "type": "array", "items": { "type": "string" }, "description": "The ids of the responses to void, from listSurveyResponses; at most 50." },
            "reason": { "type": "string", "description": "Why the responses are voided. It is kept on each response." }
          },
          "required": ["survey", "responseIds", "reason"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.VoidSurveyResponse;

    /// <inheritdoc />
    public override string Description => "Voids chosen responses of a survey with a reason, so they stop counting in results, limits and grades; they are kept. The user's own responses, and graded ones the user may not change, are left as they were.";

    /// <inheritdoc />
    public override System.Text.Json.JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override SurveyResponseRemovalKind Kind => SurveyResponseRemovalKind.Void;
}

/// <summary>
/// Deletes chosen responses of a survey for good.
/// </summary>
public sealed class DeleteSurveyResponseTool : RemoveSurveyResponsesToolBase
{
    private static readonly System.Text.Json.JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "responseIds": { "type": "array", "items": { "type": "string" }, "description": "The ids of the responses to delete, from listSurveyResponses; at most 50." }
          },
          "required": ["survey", "responseIds"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.DeleteSurveyResponse;

    /// <inheritdoc />
    public override string Description => "Deletes chosen responses of a survey for good; this can't be undone. The user's own responses, and graded ones the user may not change, are left as they were.";

    /// <inheritdoc />
    public override System.Text.Json.JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override SurveyResponseRemovalKind Kind => SurveyResponseRemovalKind.Delete;
}
