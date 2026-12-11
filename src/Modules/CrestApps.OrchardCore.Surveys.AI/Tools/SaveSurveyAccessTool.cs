using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Changes a survey's access and settings page as the page does: who may respond (audience), anonymity, when it opens and
/// closes and the weekly schedule, limits per day, week, month and in total, cooldown, uniqueness, maximum responses,
/// CAPTCHA, the statement respondents accept, retention, and the survey's title, technical name, notes and tags. Every
/// editor of the page checks the values (anonymity can't change once there are responses, adding an audience needs the
/// right to manage audiences...), and the survey is saved only when all of them accept them. Without fields it shows the
/// page's fields. These settings are live: they apply without a new version. Neither the anonymity secret nor a password
/// is shown or set here.
/// </summary>
public sealed class SaveSurveyAccessTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was saved";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "fields": { "type": "object", "description": "The fields to change, named as this tool returns them without fields, with their new values. Opens and Closes are the site's local time without an offset, such as 2026-12-31T17:00:00. Leave it out to read the fields and their current values first." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.SaveSurveyAccess;

    /// <inheritdoc />
    public override string Description => "Sets who may respond to a survey and how, live without a new version: audience, anonymity, opens and closes, weekly schedule, limits per day, week, month and in total, cooldown, uniqueness, maximum responses, CAPTCHA, statement, retention, and the title, technical name, notes and tags. Without fields, shows the fields and their current values.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, Refused, cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var accessEditor = services.GetRequiredService<SurveyAccessEditor>();
        var replay = new SurveyEditorReplay();

        replay.Capture(await accessEditor.BuildEditorAsync(survey, replay));

        if (ReadNode(arguments, "fields") is not JsonObject fields || fields.Count == 0)
        {
            return Json(new { survey = survey.Name, editor = "access", values = replay.Describe() });
        }

        if (replay.Unreadable.Count > 0)
        {
            return $"{Refused}: this page can't be changed from a chat ({string.Join("; ", replay.Unreadable)}). Change it on the survey's access and settings page.";
        }

        var problems = replay.Apply(fields);

        if (problems.Count > 0)
        {
            return $"{Refused}: {string.Join(" ", problems)}";
        }

        // The editors change the survey in place before they are all checked; a refused save puts it back, so nothing
        // else saved in this request writes the refused values.
        var snapshot = Snapshot.Of(survey);
        var (_, saved) = await accessEditor.UpdateAsync(survey, replay, SurveyUserIds.Of(user), cancellationToken);

        if (!saved)
        {
            snapshot.Restore(survey);

            return $"{Refused}: {string.Join(" ", replay.Errors())}";
        }

        return Json(new
        {
            message = $"The access and settings of '{survey.Name}' have been saved. They apply at once.",
            survey = survey.Name,
        });
    }

    private sealed record Snapshot(string Title, string Name, string Description, List<string> Tags, SurveyAccessSettings Access, SurveyRetentionSettings Retention)
    {
        public static Snapshot Of(Survey survey)
            => new(
                survey.Title,
                survey.Name,
                survey.Description,
                [.. survey.Tags ?? []],
                SurveyDefinitionClonerExtensions.CloneAccess(survey.Access ?? new SurveyAccessSettings()),
                new SurveyRetentionSettings { Days = survey.Retention?.Days, Action = survey.Retention?.Action ?? RetentionAction.Delete });

        public void Restore(Survey survey)
        {
            survey.Title = Title;
            survey.Name = Name;
            survey.Description = Description;
            survey.Tags = Tags;
            survey.Access = Access;
            survey.Retention = Retention;
        }
    }
}
