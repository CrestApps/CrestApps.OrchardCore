using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Creates a new draft survey, as the new survey page does: from one of its templates (no AI model is asked), or drafted
/// by the AI model from instructions or a document. The draft is saved for the author to review and is never published
/// by the tool.
/// </summary>
public sealed class CreateSurveyDraftTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was created";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "template": { "type": "string", "description": "The technical name of a template of the new survey page, such as blank, to create the survey from it without the AI model. Give this or instructions, not both. An unknown name returns the templates." },
            "instructions": { "type": "string", "description": "What the survey is for and what it should ask, or the text of a document to turn into a survey, for the AI model to draft it from. Give this or template, not both." },
            "title": { "type": "string", "description": "The survey's title. Required with a template; optional with instructions, where the model's title is taken when it is left out." },
            "name": { "type": "string", "description": "Optional, with a template only. The technical name: lowercase letters, digits and dashes, not used by another survey. Made from the title when left out." },
            "kind": { "type": "string", "enum": ["Survey", "Quiz", "Poll"], "description": "Optional, with instructions only. The kind of survey; Survey by default. A template has its own kind." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.CreateSurveyDraft;

    /// <inheritdoc />
    public override string Description => "Creates a new survey, poll or quiz as a draft for the user to review in the survey designer: from a template of the new survey page (template, with a title), or drafted by the AI model from instructions or a document (instructions). Give one of the two. It never publishes the survey; tell the user to review and publish it.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var template = Read(arguments, "template");
        var instructions = Read(arguments, "instructions");

        if (template is not null && instructions is not null)
        {
            return $"{Refused}: give either a template or instructions, not both.";
        }

        if (template is null && instructions is null)
        {
            if (!await CanCreateAsync(services, user))
            {
                return $"{Refused}: {Lower(SurveyDraftAssistant.NotAllowed)}";
            }

            return $"{Refused}: give instructions for the AI model to draft the survey from, or one of these templates: {Describe(await services.GetRequiredService<SurveyTemplateCatalog>().ListAsync(cancellationToken))}.";
        }

        return template is not null
            ? await FromTemplateAsync(arguments, services, user, template, cancellationToken)
            : await FromInstructionsAsync(arguments, services, user, instructions, cancellationToken);
    }

    private static async Task<object> FromTemplateAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, string templateName, CancellationToken cancellationToken)
    {
        // The new survey page's check: Manage own surveys, before the templates are even listed.
        if (!await CanCreateAsync(services, user))
        {
            return $"{Refused}: {Lower(SurveyDraftAssistant.NotAllowed)}";
        }

        var catalog = services.GetRequiredService<SurveyTemplateCatalog>();
        var templates = await catalog.ListAsync(cancellationToken);
        var template = templates.FirstOrDefault(item => string.Equals(item.Name, templateName, StringComparison.Ordinal))
            ?? templates.FirstOrDefault(item => string.Equals(item.Name, templateName, StringComparison.OrdinalIgnoreCase));

        if (template is null)
        {
            return $"{Refused}: there is no template '{templateName}'. The templates are: {Describe(templates)}.";
        }

        var title = Read(arguments, "title");

        if (title is null)
        {
            return $"{Refused}: a survey made from a template needs a title.";
        }

        var name = Read(arguments, "name");

        switch (await catalog.CheckNameAsync(name, cancellationToken))
        {
            case SurveyNameProblem.Invalid:
                return $"{Refused}: the technical name may hold only lowercase letters, digits and dashes (at most 100).";
            case SurveyNameProblem.Taken:
                return $"{Refused}: another survey uses the technical name '{name}'. Choose another, or leave it out to make one from the title.";
        }

        var survey = await catalog.CreateAsync(template, title, name, cancellationToken);

        return Json(new
        {
            name = survey.Name,
            title = survey.Title,
            kind = survey.Kind,
            status = survey.Status.ToString(),
            template = template.Name,
            designer = AdminPath(services, $"surveys/{survey.ItemId}/design"),
            message = "The survey was created as a draft from the template. Review it in the designer, then publish it.",
        });
    }

    private static async Task<object> FromInstructionsAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, string instructions, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<SurveyDraftAssistant>().DraftAsync(user, Read(arguments, "title"), instructions, Read(arguments, "kind"), cancellationToken);

        if (result.Error is not null)
        {
            return $"{Refused}: {Lower(result.Error)}";
        }

        return Json(new
        {
            name = result.Survey.Name,
            title = result.Survey.Title,
            kind = result.Survey.Kind,
            status = result.Survey.Status.ToString(),
            designer = AdminPath(services, $"surveys/{result.Survey.ItemId}/design"),
            problems = result.Messages.Select(message => new { error = message.IsError, message = message.Message }),
        });
    }

    private static async Task<bool> CanCreateAsync(IServiceProvider services, ClaimsPrincipal user)
        => await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, SurveysPermissions.ManageOwnSurveys);

    private static string Lower(string sentence)
        => string.IsNullOrEmpty(sentence) ? sentence : char.ToLowerInvariant(sentence[0]) + sentence[1..];

    private static string Describe(IReadOnlyList<SurveyTemplateDescriptor> templates)
        => templates.Count == 0
            ? "none"
            : string.Join("; ", templates.Select(template => $"{template.Name} ({template.Title}, {template.Kind})"));
}
