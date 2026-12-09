using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Retires, restores or moves chosen questions of a bank, as the bulk actions of the bank's page do, through
/// <see cref="IQuestionBankManager"/> and with the Manage question banks permission.
/// </summary>
public sealed class ChangeBankQuestionsTool : QuestionBankToolBase
{
    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "action": { "type": "string", "enum": ["retire", "restore", "move"], "description": "Retire the questions (new draws skip them), restore retired ones, or move them to another bank." },
            "questionIds": { "type": "array", "items": { "type": "string" }, "description": "The ids of the questions, from listBankQuestions." },
            "targetBank": { "type": "string", "description": "For move: the technical name or id of the bank the questions move to." }
          },
          "required": ["action", "questionIds"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ChangeBankQuestions;

    /// <inheritdoc />
    public override string Description => "Retires, restores, or moves chosen questions of a question bank to another bank. Retired questions stay in the bank but new draws skip them; published surveys keep the questions they drew.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        const string Refused = "Nothing was changed";

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, SurveysPermissions.ManageQuestionBanks))
        {
            return $"{Refused}: the user isn't allowed to manage question banks.";
        }

        var ids = ReadStrings(arguments, "questionIds");

        if (ids.Count == 0)
        {
            return $"{Refused}: give the ids of the questions (find them with {SurveysAIConstants.Tools.ListBankQuestions}).";
        }

        var manager = services.GetRequiredService<IQuestionBankManager>();
        var action = Read(arguments, "action")?.ToLowerInvariant();
        int changed;
        string target = null;

        switch (action)
        {
            case "retire":
            case "restore":
                changed = await manager.RetireQuestionsAsync(ids, retired: action == "retire", cancellationToken);
                break;

            case "move":
                var (bank, error) = await AuthorizeBankAsync(services, user, Read(arguments, "targetBank"), SurveysPermissions.ManageQuestionBanks, Refused, cancellationToken);

                if (bank is null)
                {
                    return error;
                }

                target = bank.Name;
                changed = await manager.MoveQuestionsAsync(ids, bank.ItemId, cancellationToken);
                break;

            default:
                return $"{Refused}: the action must be retire, restore or move.";
        }

        return Json(new
        {
            action,
            targetBank = target,
            changed,
            asked = ids.Count,
            note = changed < ids.Count ? "Questions not found, or already as asked, were left as they were." : null,
        });
    }
}
