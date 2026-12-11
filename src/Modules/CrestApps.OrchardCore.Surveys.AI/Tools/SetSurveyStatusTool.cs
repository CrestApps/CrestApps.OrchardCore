using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Opens, closes, archives or unarchives a survey, as the survey list's actions do: Open and Closed move both ways, a
/// closed survey can be archived, and unarchiving brings an archived survey back as closed. It needs the right to publish
/// the survey, as the page does.
/// </summary>
public sealed class SetSurveyStatusTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was changed";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "status": { "type": "string", "enum": ["Open", "Closed", "Archived", "Unarchive"], "description": "The new status. Unarchive brings an archived survey back as closed." }
          },
          "required": ["survey", "status"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.SetSurveyStatus;

    /// <inheritdoc />
    public override string Description => "Opens, closes, archives or unarchives a survey. Closing stops every respondent at once; archiving hides a closed survey from the list; unarchiving brings it back as closed. A draft that was never published opens by publishing it.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var requested = Read(arguments, "status");
        SurveyStatus status;

        if (string.Equals(requested, "Unarchive", StringComparison.OrdinalIgnoreCase))
        {
            status = SurveyStatus.Closed;
        }
        else if (!Enum.TryParse(requested, ignoreCase: true, out status) || status is SurveyStatus.Draft || !Enum.IsDefined(status))
        {
            return $"{Refused}: status must be Open, Closed, Archived or Unarchive.";
        }

        // Opening and closing a survey is part of publishing it, on the page as here.
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Publish, Refused, cancellationToken);

        if (survey is null)
        {
            return error;
        }

        if (string.Equals(requested, "Unarchive", StringComparison.OrdinalIgnoreCase) && survey.Status != SurveyStatus.Archived)
        {
            return $"{Refused}: '{survey.Name}' is not archived; it is {survey.Status}.";
        }

        var previous = survey.Status;
        var result = await services.GetRequiredService<ISurveyManager>().ChangeStatusAsync(survey.ItemId, status, cancellationToken);

        if (result != SurveyErrorCode.None)
        {
            var next = SurveyStatusTransitions.Manual.Next(previous);

            return next.Count == 0
                ? $"{Refused}: '{survey.Name}' is {previous} and can't move to another status here{(previous == SurveyStatus.Draft ? "; publish it to open it" : string.Empty)}."
                : $"{Refused}: '{survey.Name}' is {previous} and can only move to {string.Join(" or ", next)}.";
        }

        return Json(new
        {
            message = status switch
            {
                SurveyStatus.Open => $"'{survey.Name}' is open.",
                SurveyStatus.Closed => $"'{survey.Name}' is closed.",
                SurveyStatus.Archived => $"'{survey.Name}' is archived.",
                _ => $"'{survey.Name}' has been updated.",
            },
            previousStatus = previous.ToString(),
            status = status.ToString(),
        });
    }
}
