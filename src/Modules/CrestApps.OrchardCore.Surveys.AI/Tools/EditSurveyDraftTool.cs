using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Changes a survey's draft as the designer does: outline commands (add, move, duplicate and delete pages and questions),
/// the question editor (text, code, required, logic, validation, choices, rows, scoring, answer key, feedback and each
/// type's settings), the page editor (visibility, branches, pools, time limit) and the survey-wide settings (general,
/// scoring, endings, quotas, variables, categories). Every change runs through the same editors and checks as the page,
/// on a copy of the draft, and the draft is saved once, only when every change passed. A read mode shows the editable
/// fields of a question, a page or the settings without saving.
/// </summary>
public sealed class EditSurveyDraftTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was saved";

    // The prefix the page editor's fields are kept under while they are replayed.
    private const string PagePrefix = "Page";

    private static readonly string[] _outlineCommands = ["addPage", "addQuestion", "move", "movePage", "delete", "deletePage", "duplicate", "duplicatePage"];

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "show": { "type": "string", "description": "Read mode, saves nothing: 'outline' (pages, questions, endings and the question types), 'settings' (the survey-wide settings fields), or a question's or page's id or code (that editor's fields, their current values, and read-only option lists and rule sources). Read a question, page or the settings before changing it." },
            "changes": {
              "type": "array",
              "description": "The changes, applied in order on a copy of the draft; the draft is saved once when all of them pass, and nothing is saved when one fails. A page or question is named by id, code, or '#n' for the item step n (1-based) of this call added or duplicated.",
              "items": {
                "type": "object",
                "properties": {
                  "command": { "type": "string", "enum": ["addPage", "addQuestion", "move", "movePage", "delete", "deletePage", "duplicate", "duplicatePage", "editQuestion", "editPage", "editSettings"] },
                  "page": { "type": "string", "description": "The page (addQuestion: where it goes, the last page by default; movePage, deletePage, duplicatePage, editPage: the page)." },
                  "question": { "type": "string", "description": "The question (move, delete, duplicate, editQuestion)." },
                  "toPage": { "type": "string", "description": "move: the page the question moves to; the same page by default." },
                  "controlType": { "type": "string", "description": "addQuestion: the question type, from show 'outline'." },
                  "preset": { "type": "string", "description": "addQuestion: a preset of a question type, from show 'outline', instead of controlType." },
                  "index": { "type": "integer", "description": "addPage, addQuestion, move, movePage: the 0-based position; the end by default." },
                  "fields": { "type": "object", "description": "editQuestion, editPage, editSettings: the fields to change, named as show returns them, with their new values. A list replaces the whole list (send every row to keep, with its id); an object is changed field by field. Rules (VisibilityRule, RequiredWhen, EnabledWhen, branch Rule) take a JSON object such as {\"match\":\"All\",\"conditions\":[{\"source\":\"<question id>\",\"operator\":\"Is\",\"values\":[\"<choice id>\"]}]}." }
                },
                "required": ["command"],
                "additionalProperties": false
              }
            },
            "draftVersion": { "type": "integer", "description": "Optional. The draftVersion show returned; the changes are refused when someone changed the draft since." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.EditSurveyDraft;

    /// <inheritdoc />
    public override string Description => "Changes a survey's draft as the designer does, or shows its fields. With show, reads the outline, the survey-wide settings, or one question's or page's editable fields without saving. With changes, adds, moves, duplicates and deletes pages and questions and edits questions (text, code, required, logic rules, validation, choices, rows, scoring and answer key, feedback, type settings), pages (visibility, branches, pools, time limit) and the settings (general, scoring, endings, quotas, variables, categories). All changes pass the designer's checks and are saved together, or none is. Publishing is separate.";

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

        survey.Draft ??= new SurveyDefinition();

        var changes = ReadNode(arguments, "changes");
        var show = Read(arguments, "show");

        if (changes is null or JsonArray { Count: 0 })
        {
            return await ShowAsync(services, user, survey, show ?? "outline", cancellationToken);
        }

        if (changes is not JsonArray steps)
        {
            return $"{Refused}: changes must be a list of change objects.";
        }

        var expected = survey.DraftModifiedUtc;

        if (Read(arguments, "draftVersion") is { } version)
        {
            if (!long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || SurveyDraftStamp.ToUtc(ticks) is not { } stamp)
            {
                return $"{Refused}: draftVersion must be the number show returned.";
            }

            expected = stamp;
        }

        var draft = SurveyDefinitionCloner.Clone(survey.Draft) ?? new SurveyDefinition();
        var done = new List<object>();
        var itemIds = new List<string>();

        for (var index = 0; index < steps.Count; index++)
        {
            if (steps[index] is not JsonObject step)
            {
                return $"{Refused}: change {index + 1} must be an object with a command.";
            }

            var command = step["command"] is JsonValue commandValue && commandValue.TryGetValue<string>(out var name) ? name.Trim() : null;
            var (itemId, stepError) = await ApplyAsync(services, user, survey, draft, step, command, itemIds, cancellationToken);

            if (stepError is not null)
            {
                return $"{Refused}: change {index + 1} ({command}) was refused: {stepError}";
            }

            itemIds.Add(itemId);
            done.Add(new { change = index + 1, command, itemId });
        }

        if (await services.GetRequiredService<ISurveyManager>().SaveDraftAsync(survey, draft, expected, cancellationToken) == SurveyErrorCode.Busy)
        {
            return $"{Refused}: someone else changed the draft since it was read. Read it again with show and make the changes again.";
        }

        var problems = (await services.GetRequiredService<ISurveyDefinitionValidator>().ValidateAsync(survey, draft, cancellationToken)).Messages;

        return Json(new
        {
            message = $"The draft of '{survey.Name}' has been saved. It is not published: preview and publish it when it is ready.",
            changes = done,
            draftVersion = SurveyDraftStamp.From(survey.DraftModifiedUtc),
            problems = problems.Select(problem => new { error = problem.IsError, problem.Message, problem.PageId, problem.QuestionId }),
        });
    }

    private static async Task<(string ItemId, string Error)> ApplyAsync(
        IServiceProvider services,
        ClaimsPrincipal user,
        Survey survey,
        SurveyDefinition draft,
        JsonObject step,
        string command,
        List<string> itemIds,
        CancellationToken cancellationToken)
    {
        var pageReference = Resolve(step, "page", itemIds);
        var questionReference = Resolve(step, "question", itemIds);

        if (_outlineCommands.Contains(command, StringComparer.Ordinal))
        {
            var outline = new SurveyDraftCommand
            {
                Command = command,
                PageId = FindPage(draft, pageReference)?.Id ?? pageReference,
                QuestionId = FindQuestion(draft, questionReference)?.Id ?? questionReference,
                ToPageId = Resolve(step, "toPage", itemIds) is { } toPage ? FindPage(draft, toPage)?.Id ?? toPage : null,
                ControlType = Text(step, "controlType"),
                Preset = Text(step, "preset"),
                Index = step["index"] is JsonValue index && index.TryGetValue<int>(out var position) ? position : null,
            };

            if (command == "addQuestion" && pageReference is not null && FindPage(draft, pageReference) is null)
            {
                return (null, $"there is no page '{pageReference}'.");
            }

            var result = services.GetRequiredService<SurveyDraftEditor>().Apply(draft, outline);

            if (!result.Succeeded)
            {
                var hint = command == "addQuestion" ? $" The question types are: {string.Join(", ", QuestionTypes(services))}." : string.Empty;

                return (null, result.Error + hint);
            }

            return (result.ItemId, null);
        }

        var fields = step["fields"] as JsonObject;

        if (command is "editQuestion" or "editPage" or "editSettings" && fields is null)
        {
            return (null, "fields must be an object of the fields to change, named as show returns them.");
        }

        switch (command)
        {
            case "editQuestion":
                var question = FindQuestion(draft, questionReference);

                if (question is null)
                {
                    return (null, $"there is no question '{questionReference}'.");
                }

                return (question.Id, await EditQuestionAsync(services, survey, draft, question, fields));

            case "editPage":
                var page = FindPage(draft, pageReference);

                if (page is null)
                {
                    return (null, $"there is no page '{pageReference}'.");
                }

                return (page.Id, await EditPageAsync(services, user, survey, draft, page, fields, cancellationToken));

            case "editSettings":
                return (null, await EditSettingsAsync(services, survey, draft, fields));

            default:
                return (null, $"the command must be one of {string.Join(", ", _outlineCommands)}, editQuestion, editPage, editSettings.");
        }
    }

    private static async Task<string> EditQuestionAsync(IServiceProvider services, Survey survey, SurveyDefinition draft, SurveyQuestion question, JsonObject fields)
    {
        var editors = services.GetRequiredService<SurveyDesignerEditors>();
        var replay = new SurveyEditorReplay();

        replay.Capture(await editors.BuildQuestionEditorAsync(survey, draft, question, replay));

        if (Problem(replay, fields) is { } problem)
        {
            return problem;
        }

        // The editors also refuse a code another question or a variable uses.
        await editors.UpdateQuestionEditorAsync(survey, draft, question, replay);

        return replay.ModelState.IsValid ? null : string.Join(" ", replay.Errors());
    }

    private static async Task<string> EditSettingsAsync(IServiceProvider services, Survey survey, SurveyDefinition draft, JsonObject fields)
    {
        var editors = services.GetRequiredService<SurveyDesignerEditors>();
        var replay = new SurveyEditorReplay();

        replay.Capture(await editors.BuildSettingsEditorAsync(survey, draft, replay));

        if (Problem(replay, fields) is { } problem)
        {
            return problem;
        }

        await editors.UpdateSettingsEditorAsync(survey, draft, replay);

        return replay.ModelState.IsValid ? null : string.Join(" ", replay.Errors());
    }

    private static async Task<string> EditPageAsync(IServiceProvider services, ClaimsPrincipal user, Survey survey, SurveyDefinition draft, SurveyPage page, JsonObject fields, CancellationToken cancellationToken)
    {
        var pageEditor = services.GetRequiredService<SurveyDraftPageEditor>();
        var model = SurveyDraftPageEditor.Edit(survey, page);
        var replay = PageReplay(model);

        if (Problem(replay, fields) is { } problem)
        {
            return problem;
        }

        await replay.TryUpdateModelAsync(model, PagePrefix);

        foreach (var error in pageEditor.Validate(draft, page, model))
        {
            replay.ModelState.AddModelError($"{PagePrefix}.{error.Field}", error.Message);
        }

        if (!replay.ModelState.IsValid)
        {
            return string.Join(" ", replay.Errors());
        }

        // A pool draws from a bank only for a person who may view question banks, as on the page.
        await pageEditor.ApplyAsync(page, model, user, cancellationToken);

        return null;
    }

    private static SurveyEditorReplay PageReplay(SurveyPageEditorViewModel model)
        => new SurveyEditorReplay().CaptureModel(model, PagePrefix, nameof(SurveyPageEditorViewModel.SurveyId), nameof(SurveyPageEditorViewModel.PageId));

    private static string Problem(SurveyEditorReplay replay, JsonObject fields)
    {
        if (replay.Unreadable.Count > 0)
        {
            return $"this editor can't be changed from a chat ({string.Join("; ", replay.Unreadable)}). Change it in the designer.";
        }

        var problems = replay.Apply(fields);

        return problems.Count == 0 ? null : string.Join(" ", problems);
    }

    private static async Task<string> ShowAsync(IServiceProvider services, ClaimsPrincipal user, Survey survey, string show, CancellationToken cancellationToken)
    {
        var draft = survey.Draft;
        var draftVersion = SurveyDraftStamp.From(survey.DraftModifiedUtc);
        var editors = services.GetRequiredService<SurveyDesignerEditors>();

        if (string.Equals(show, "outline", StringComparison.OrdinalIgnoreCase))
        {
            var registry = services.GetRequiredService<ISurveyControlRegistry>();

            return Json(new
            {
                survey = survey.Name,
                draftVersion,
                hasUnpublishedChanges = survey.HasUnpublishedChanges,
                pages = draft.Pages.Select(page => new
                {
                    id = page.Id,
                    code = page.Name,
                    title = page.Title,
                    questions = page.Questions.Select(question => new
                    {
                        id = question.Id,
                        code = question.Name,
                        title = question.Title,
                        type = question.ControlType,
                        required = question.Required,
                    }),
                }),
                endings = draft.Endings.Select(ending => new { id = ending.Id, code = ending.Name, title = ending.Title, isDefault = ending.IsDefault }),
                variables = draft.Variables.Select(variable => variable.Name),
                questionTypes = QuestionTypes(services),
                presets = registry.GetPresets().Select(preset => new { preset = preset.Name, type = preset.BaseControl }),
            });
        }

        if (string.Equals(show, "settings", StringComparison.OrdinalIgnoreCase))
        {
            var replay = new SurveyEditorReplay();

            replay.Capture(await editors.BuildSettingsEditorAsync(survey, draft, replay));

            return Json(new { survey = survey.Name, draftVersion, editor = "settings", values = replay.Describe() });
        }

        if (FindQuestion(draft, show) is { } question)
        {
            var replay = new SurveyEditorReplay();

            replay.Capture(await editors.BuildQuestionEditorAsync(survey, draft, question, replay));

            return Json(new
            {
                survey = survey.Name,
                draftVersion,
                editor = "question",
                question = new { id = question.Id, code = question.Name, type = question.ControlType },
                values = replay.Describe(),
            });
        }

        if (FindPage(draft, show) is { } page)
        {
            var values = PageReplay(SurveyDraftPageEditor.Edit(survey, page)).Describe();
            var pageIndex = draft.Pages.IndexOf(page);

            // Where a branch may go: a later page or an ending, written as the page posts it.
            values["readOnly"] = new JsonObject
            {
                ["Targets"] = new JsonArray([
                    .. draft.Pages.Skip(pageIndex + 1).Select(later => (JsonNode)new JsonObject { ["value"] = "page:" + later.Id, ["text"] = later.Title ?? later.Name }),
                    .. draft.Endings.Select(ending => (JsonNode)new JsonObject { ["value"] = "ending:" + ending.Id, ["text"] = ending.Title ?? ending.Name }),
                ]),
            };

            return Json(new
            {
                survey = survey.Name,
                draftVersion,
                editor = "page",
                page = new { id = page.Id, code = page.Name },
                values,
            });
        }

        return $"Nothing was shown: '{show}' is not 'outline', 'settings', or a question's or page's id or code of the draft of '{survey.Name}'. Read the outline first.";
    }

    private static IEnumerable<string> QuestionTypes(IServiceProvider services)
        => services.GetRequiredService<ISurveyControlRegistry>().GetControls().Select(control => control.Name).Order(StringComparer.Ordinal);

    private static string Text(JsonObject step, string name)
        => step[name] is JsonValue node && node.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    private static string Resolve(JsonObject step, string name, List<string> itemIds)
    {
        var value = Text(step, name);

        // '#n' names the item step n of this call added, duplicated or edited.
        if (value is ['#', .. var rest] && int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= itemIds.Count)
        {
            return itemIds[number - 1];
        }

        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static SurveyPage FindPage(SurveyDefinition definition, string reference)
        => string.IsNullOrEmpty(reference)
            ? null
            : definition.Pages.FirstOrDefault(page => page.Id == reference)
                ?? definition.Pages.FirstOrDefault(page => string.Equals(page.Name, reference, StringComparison.OrdinalIgnoreCase));

    private static SurveyQuestion FindQuestion(SurveyDefinition definition, string reference)
        => string.IsNullOrEmpty(reference)
            ? null
            : SurveyDefinitions.FindQuestion(definition, reference)
                ?? SurveyDefinitions.Questions(definition).Select(item => item.Question).FirstOrDefault(question => string.Equals(question.Name, reference, StringComparison.OrdinalIgnoreCase));
}
