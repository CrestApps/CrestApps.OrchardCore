using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists the surveys the signed-in person answered or started, as their My Surveys page (<c>surveys/my</c>) does through
/// <see cref="SurveyMyResponses"/>: only their own responses, never another person's, with the link to continue one in
/// progress or review one completed.
/// </summary>
public sealed class ListMySurveyResponsesTool : SurveysAIToolBase
{
    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ListMySurveyResponses;

    /// <inheritdoc />
    public override string Description => "Lists the surveys, polls and quizzes the signed-in person answered or started, newest first, with the link to continue one in progress or review one completed. Only the person's own responses.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var items = await services.GetRequiredService<SurveyMyResponses>().ListAsync(SurveyUserIds.Of(user), SurveysConstants.PageSize, cancellationToken);

        if (items.Count == 0)
        {
            return "You have not responded to any survey yet.";
        }

        var rows = new List<object>();

        foreach (var item in items)
        {
            var response = item.Response;

            rows.Add(new
            {
                survey = item.Title,
                number = response.Number,
                status = response.Status switch
                {
                    SurveyResponseStatus.InProgress => "In progress",
                    SurveyResponseStatus.Completed => "Completed",
                    SurveyResponseStatus.ScreenedOut => "Screened out",
                    SurveyResponseStatus.Abandoned => "Abandoned",
                    _ => response.Status.ToString(),
                },
                started = await LocalTimeAsync(services, response.StartedUtc),
                completed = await LocalTimeAsync(services, response.CompletedUtc),
                continueUrl = response.Status == SurveyResponseStatus.InProgress ? "~/s/r/" + response.ItemId : null,
                reviewUrl = response.Status == SurveyResponseStatus.Completed ? "~/s/r/" + response.ItemId + "/review" : null,
            });
        }

        return Json(new
        {
            responses = rows,
            allUrl = "~/surveys/my",
        });
    }
}
