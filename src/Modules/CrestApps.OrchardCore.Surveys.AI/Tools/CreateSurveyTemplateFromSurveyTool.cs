using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Saves a survey's draft as a reusable template, as the Add Template page does when it starts from a survey, through the
/// shared <see cref="SurveyTemplateEditor"/>: it needs the Manage survey templates permission and the right to edit the
/// survey (a template carries the draft with its answer keys), and never copies a survey a course owns.
/// </summary>
public sealed class CreateSurveyTemplateFromSurveyTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was saved";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The technical name or id of the survey whose draft becomes the template." },
            "title": { "type": "string", "description": "Optional. The template's title. Default: the survey's title." },
            "name": { "type": "string", "description": "Optional. The template's technical name. Default: made from the title." },
            "description": { "type": "string", "description": "Optional. What the template is for, shown when a survey is created." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.CreateSurveyTemplateFromSurvey;

    /// <inheritdoc />
    public override string Description => "Saves a survey's draft, with its questions, logic and answer keys, as a reusable template new surveys can start from. Needs the right to manage survey templates and to edit the survey.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, SurveysPermissions.ManageSurveyTemplates))
        {
            return $"{Refused}: the user isn't allowed to manage survey templates.";
        }

        var reference = Read(arguments, "survey");
        var found = await FindSurveyAsync(services, reference, cancellationToken);

        if (found is null)
        {
            return $"{Refused}: there is no survey '{reference}'. Find it with {SurveysAIConstants.Tools.ListSurveys}.";
        }

        var editor = services.GetRequiredService<SurveyTemplateEditor>();
        var survey = await editor.FindCopyableSurveyAsync(user, found.ItemId, cancellationToken);

        if (survey is null)
        {
            return found.Owner is not null
                ? $"{Refused}: the survey '{found.Name}' belongs to another record, such as a course, and is never copied into a template."
                : $"{Refused}: the user isn't allowed to edit the survey '{found.Name}', so its draft can't be copied.";
        }

        var template = editor.New(user);
        var errors = await editor.ApplyAsync(user, template, new SurveyTemplateFields
        {
            Title = Read(arguments, "title") ?? survey.Title,
            Name = Read(arguments, "name"),
            Description = Read(arguments, "description"),
            Kind = survey.Kind,
            FromSurveyId = survey.ItemId,
        }, isNew: true, cancellationToken);

        if (errors.Count > 0)
        {
            return Json(new
            {
                saved = false,
                errors = errors.Select(error => new { field = error.Field, message = error.Message }),
                note = $"{Refused}. Fix the fields named in the errors and try again.",
            });
        }

        await editor.SaveAsync(template, isNew: true, cancellationToken);

        return Json(new
        {
            saved = true,
            id = template.ItemId,
            name = template.Name,
            title = template.Title,
            kind = template.Kind,
            questions = template.Definition?.Pages?.Sum(page => page.Questions?.Count ?? 0) ?? 0,
            editUrl = AdminPath(services, $"surveys/templates/{template.ItemId}"),
            note = "New surveys can start from this template.",
        });
    }
}
