using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Banks;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Adds a question to a bank, or changes one, as the bank's question page does: the question editor is replayed through
/// its display drivers (<see cref="SurveyEditorReplay"/>), so every per-type setting, choice, answer key and check the page
/// has is set and checked the same way, then the bank's fields are applied and the question saved through the shared
/// <see cref="BankQuestionEditor"/>, with the Manage question banks permission. Without fields it returns the editor's
/// fields with their current values.
/// </summary>
public sealed class SaveBankQuestionTool : QuestionBankToolBase
{
    private const string Refused = "Nothing was saved";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "questionId": { "type": "string", "description": "The id of the question to change, from listBankQuestions. Leave it out to add a question." },
            "bank": { "type": "string", "description": "To add a question: the bank's technical name or id." },
            "type": { "type": "string", "description": "To add a question: its question type or preset, such as SingleChoice, MultipleChoice, ShortText, LongText, Number or Rating. Call without fields to see the editor's fields." },
            "fields": { "type": "object", "description": "Optional. The question editor's fields to set, keyed as the editor names them (call without fields to read them with their current values). Only the fields given change." },
            "tags": { "type": "array", "items": { "type": "string" }, "description": "Optional. The question's tags; the whole list." },
            "difficulty": { "type": "integer", "minimum": 1, "maximum": 5, "description": "Optional. From 1 (easiest) to 5 (hardest)." },
            "retired": { "type": "boolean", "description": "Optional. True to retire the question, so new draws skip it." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.SaveBankQuestion;

    /// <inheritdoc />
    public override string Description => "Adds a question to a question bank, or changes one, through the bank's question editor: its text, choices, answer key, points and other settings of its type, plus its tags, difficulty and whether it is retired. Without fields it returns the editor's fields and their current values.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, SurveysPermissions.ManageQuestionBanks))
        {
            return $"{Refused}: the user isn't allowed to manage question banks.";
        }

        var editor = services.GetRequiredService<BankQuestionEditor>();
        var questionId = Read(arguments, "questionId");
        BankQuestion question;
        QuestionBank bank;
        var isNew = questionId is null;

        if (isNew)
        {
            (bank, var error) = await AuthorizeBankAsync(services, user, Read(arguments, "bank"), SurveysPermissions.ManageQuestionBanks, Refused, cancellationToken);

            if (bank is null)
            {
                return error;
            }

            var type = Read(arguments, "type");
            question = type is null ? null : await editor.NewAsync(bank.ItemId, type, cancellationToken);

            if (question is null)
            {
                var types = services.GetRequiredService<ISurveyControlRegistry>().GetControls()
                    .Where(control => control.Has(SurveyControlCapabilities.Answerable))
                    .Select(control => control.Name);

                return $"{Refused}: give the question's type. The types are: {string.Join(", ", types)}.";
            }
        }
        else
        {
            question = await services.GetRequiredService<BankQuestionStore>().FindByIdAsync(questionId, cancellationToken);
            bank = question is null ? null : await services.GetRequiredService<QuestionBankStore>().FindByIdAsync(question.BankId, cancellationToken);

            if (bank is null)
            {
                return $"{Refused}: there is no bank question '{questionId}'. Find it with {SurveysAIConstants.Tools.ListBankQuestions}.";
            }
        }

        var replay = new SurveyEditorReplay();

        replay.Capture(await editor.BuildEditorAsync(question, replay, isNew));

        if (replay.Unreadable.Count > 0)
        {
            return $"{Refused}: this question's editor can't be changed from a chat ({string.Join("; ", replay.Unreadable)}). Change it on the bank's page.";
        }

        var fields = ReadNode(arguments, "fields") as JsonObject;
        var tags = arguments.ContainsKey("tags") ? ReadStrings(arguments, "tags") : null;
        var difficulty = ReadInt(arguments, "difficulty");
        var retired = ReadBool(arguments, "retired");

        if ((fields is null || fields.Count == 0) && tags is null && difficulty is null && retired is null)
        {
            return Json(new
            {
                saved = false,
                bank = bank.Name,
                questionId = isNew ? null : question.ItemId,
                type = question.Question?.ControlType,
                editor = replay.Describe(),
                tags = question.Tags ?? [],
                difficulty = question.Difficulty,
                retired = question.Retired,
                note = $"{Refused} yet. Call saveBankQuestion again with the fields to set.",
            });
        }

        var problems = replay.Apply(fields);

        if (problems.Count > 0)
        {
            return $"{Refused}: {string.Join(" ", problems)}";
        }

        if (difficulty is < 1 or > 5)
        {
            return $"{Refused}: the difficulty must be from 1 to 5.";
        }

        var (_, result) = await editor.SaveAsync(question, replay, isNew, new BankQuestionFields
        {
            Tags = tags is null ? string.Join(", ", question.Tags ?? []) : string.Join(", ", tags),
            Difficulty = difficulty ?? question.Difficulty,
            Retired = retired ?? question.Retired,
        }, cancellationToken);

        if (result is null)
        {
            return $"{Refused}: {string.Join(" ", replay.Errors())}";
        }

        if (!result.Succeeded)
        {
            return $"{Refused}: {string.Join(" ", result.Errors)}";
        }

        return Json(new
        {
            saved = true,
            created = isNew,
            bank = bank.Name,
            question = Describe(question, await LocalTimeAsync(services, question.ModifiedUtc ?? question.CreatedUtc)),
        });
    }
}
