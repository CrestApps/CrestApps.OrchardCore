using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Deletes chosen questions of a bank, as the Delete bulk action of the bank's page does, through
/// <see cref="IQuestionBankManager.DeleteQuestionsAsync"/> and with the Manage question banks permission. Published
/// surveys keep the questions they drew.
/// </summary>
public sealed class DeleteBankQuestionsTool : QuestionBankToolBase
{
    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "questionIds": { "type": "array", "items": { "type": "string" }, "description": "The ids of the questions to delete, from listBankQuestions." }
          },
          "required": ["questionIds"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.DeleteBankQuestions;

    /// <inheritdoc />
    public override string Description => "Deletes chosen questions of a question bank for good; this can't be undone. Published surveys keep the questions they drew. To stop drawing a question but keep it, retire it with changeBankQuestions instead.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, SurveysPermissions.ManageQuestionBanks))
        {
            return "Nothing was deleted: the user isn't allowed to manage question banks.";
        }

        var ids = ReadStrings(arguments, "questionIds");

        if (ids.Count == 0)
        {
            return $"Nothing was deleted: give the ids of the questions (find them with {SurveysAIConstants.Tools.ListBankQuestions}).";
        }

        var deleted = await services.GetRequiredService<IQuestionBankManager>().DeleteQuestionsAsync(ids, cancellationToken);

        return Json(new
        {
            deleted,
            asked = ids.Count,
            note = deleted < ids.Count ? "Ids that are not bank questions were left out." : null,
        });
    }
}
