using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists the questions of a question bank as the bank's page does, with its filters and the View question banks
/// permission.
/// </summary>
public sealed class ListBankQuestionsTool : QuestionBankToolBase
{
    private const int MaxResults = 50;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "bank": { "type": "string", "description": "The question bank's technical name or id." },
            "type": { "type": "string", "description": "Optional. Only questions of this question type, such as SingleChoice or LongText." },
            "tag": { "type": "string", "description": "Optional. Only questions with this tag." },
            "difficulty": { "type": "integer", "minimum": 1, "maximum": 5, "description": "Optional. Only questions of this difficulty, from 1 (easiest) to 5 (hardest)." },
            "show": { "type": "string", "enum": ["active", "retired", "all"], "description": "Optional. Active questions (the default), retired ones, or all." },
            "search": { "type": "string", "description": "Optional. Words of the question's text or name." },
            "skip": { "type": "integer", "description": "Optional. How many questions to skip, to read the next page. Default 0." },
            "take": { "type": "integer", "description": "Optional. How many questions to return, at most 50. Default 25." }
          },
          "required": ["bank"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ListBankQuestions;

    /// <inheritdoc />
    public override string Description => "Lists the questions of a question bank: id, name, text, question type, tags, difficulty and whether each is retired. Filters by type, tag, difficulty, active or retired, and words.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (bank, error) = await AuthorizeBankAsync(services, user, Read(arguments, "bank"), SurveysPermissions.ViewQuestionBanks, "Nothing was listed", cancellationToken);

        if (bank is null)
        {
            return error;
        }

        var skip = Math.Max(0, ReadInt(arguments, "skip") ?? 0);
        var take = Math.Clamp(ReadInt(arguments, "take") ?? 25, 1, MaxResults);
        var (count, items) = await services.GetRequiredService<IQuestionBankQueries>().ListQuestionsAsync(new BankQuestionQuery
        {
            BankId = bank.ItemId,
            ControlType = Read(arguments, "type"),
            Tag = Read(arguments, "tag"),
            Difficulty = ReadInt(arguments, "difficulty"),
            Retired = Read(arguments, "show")?.ToLowerInvariant() switch
            {
                "retired" => true,
                "all" => null,
                _ => false,
            },
            Search = Read(arguments, "search"),
            Skip = skip,
            Take = take,
        }, cancellationToken);
        var rows = new List<object>();

        foreach (var question in items)
        {
            rows.Add(Describe(question, await LocalTimeAsync(services, question.ModifiedUtc ?? question.CreatedUtc)));
        }

        return Json(new
        {
            bank = bank.Name,
            bankId = bank.ItemId,
            count,
            skip,
            questions = rows,
            note = rows.Count == 0 ? "No question of the bank matches these filters." : null,
        });
    }
}
