using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys.Core.Schemas;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Json.Schema;

namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// Drafts a new survey from an author's instructions or a document, or more pages of one: the model writes a definition
/// that follows the definition JSON schema, which is checked against the schema and saved as a draft. It is never published.
/// </summary>
public sealed class SurveyDraftAssistant
{
    /// <summary>
    /// No AI model is set up.
    /// </summary>
    public const string NoModel = "No AI model is set up for this site.";

    /// <summary>
    /// The model's answer was not a valid survey definition.
    /// </summary>
    public const string InvalidDraft = "The AI model did not write a valid survey definition. Try again with clearer instructions, or with fewer pages at a time: draft the first pages, then add the others in parts.";

    /// <summary>
    /// The survey is gone.
    /// </summary>
    public const string NotFound = "The survey was not found.";

    /// <summary>
    /// The draft changed while the model wrote.
    /// </summary>
    public const string Changed = "Someone changed the survey's draft while the pages were written, so nothing was saved. Try again.";

    /// <summary>
    /// The longest instructions the model is given.
    /// </summary>
    public const int MaxInstructionsLength = 20_000;

    private static readonly JsonSerializerOptions _definitionOptions = new(JsonSerializerDefaults.General)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private readonly ISurveysAICompleter _completer;
    private readonly SurveyDefinitionSchemaBuilder _schemaBuilder;
    private readonly ISurveyControlRegistry _registry;
    private readonly ISurveyManager _surveys;
    private readonly ISurveyDefinitionValidator _validator;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyDraftAssistant"/> class.
    /// </summary>
    /// <param name="completer">The AI completer.</param>
    /// <param name="schemaBuilder">The definition schema builder.</param>
    /// <param name="registry">The question type registry.</param>
    /// <param name="surveys">The survey manager.</param>
    /// <param name="validator">The definition validator.</param>
    public SurveyDraftAssistant(
        ISurveysAICompleter completer,
        SurveyDefinitionSchemaBuilder schemaBuilder,
        ISurveyControlRegistry registry,
        ISurveyManager surveys,
        ISurveyDefinitionValidator validator)
    {
        _completer = completer;
        _schemaBuilder = schemaBuilder;
        _registry = registry;
        _surveys = surveys;
        _validator = validator;
    }

    /// <summary>
    /// Drafts a survey.
    /// </summary>
    /// <param name="title">The title, or <see langword="null"/> to take the model's.</param>
    /// <param name="instructions">The instructions or document text.</param>
    /// <param name="kind">The kind of survey, or <see langword="null"/> for a survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The draft or the error.</returns>
    public async Task<SurveyDraftResult> DraftAsync(string title, string instructions, string kind, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(instructions))
        {
            return new SurveyDraftResult { Error = InvalidDraft };
        }

        var (definition, error) = await WriteAsync(instructions, survey: null, cancellationToken);

        if (error is not null)
        {
            return new SurveyDraftResult { Error = error };
        }

        // Respondents see the definition's title, so the title the author gave is the one it takes.
        if (!string.IsNullOrWhiteSpace(title))
        {
            definition.Title = title.Trim();
        }

        var survey = await SurveyDraftWriter.CreateAsync(_surveys, new SurveyCreateRequest
        {
            Title = definition.Title,
            Kind = DraftKind(kind),
            Definition = definition,
        }, cancellationToken);

        return await DescribeAsync(survey, survey.Draft, definition, instructions, cancellationToken);
    }

    /// <summary>
    /// Drafts more pages of a survey and adds them after the last page of its draft. A model writes a large survey badly, or
    /// not at all, in one answer; this way it is written a few pages at a time, with rules that read the pages already there.
    /// </summary>
    /// <param name="survey">The survey, which the caller may manage.</param>
    /// <param name="instructions">What the new pages ask, or the part of a document they come from.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey with the problems of its whole draft, or the error.</returns>
    public async Task<SurveyDraftResult> AddPagesAsync(Survey survey, string instructions, CancellationToken cancellationToken)
    {
        if (survey is null)
        {
            return new SurveyDraftResult { Error = NotFound };
        }

        if (string.IsNullOrWhiteSpace(instructions))
        {
            return new SurveyDraftResult { Error = InvalidDraft };
        }

        // The caller's copy can be older than the pages an earlier call of the same chat turn added.
        survey = await SurveyDraftWriter.ReadAsync(_surveys, survey.ItemId, cancellationToken);

        if (survey is null)
        {
            return new SurveyDraftResult { Error = NotFound };
        }

        // The draft the model continues: its pages are saved only after this version of it.
        var stamp = survey.DraftModifiedUtc;
        var (added, error) = await WriteAsync(instructions, survey.Draft ?? new SurveyDefinition(), cancellationToken);

        if (error is not null)
        {
            return new SurveyDraftResult { Error = error };
        }

        SurveyDefinition draft = null;
        var merge = new SurveyDraftMergeResult();
        var saved = await SurveyDraftWriter.SaveAsync(
            _surveys,
            survey.ItemId,
            stamp,
            current =>
            {
                draft = current;
                merge = SurveyDraftMerger.Append(current, added, _registry);

                return merge.ReusedNames.Count == 0;
            },
            cancellationToken);

        if (merge.ReusedNames.Count > 0)
        {
            return new SurveyDraftResult { Error = $"The AI model gave new questions or variables names the survey already uses ({string.Join(", ", merge.ReusedNames)}), so nothing was saved. Try again and give the new ones other names." };
        }

        if (saved != SurveyErrorCode.None)
        {
            return new SurveyDraftResult { Error = saved == SurveyErrorCode.NotFound ? NotFound : Changed };
        }

        var result = await DescribeAsync(survey, draft, added, instructions, cancellationToken);
        result.NotAdded = merge.NotAdded;
        result.MadeScored = merge.MadeScored;
        result.WithoutPoints = merge.WithoutPoints;

        return result;
    }

    private async Task<(SurveyDefinition Definition, string Error)> WriteAsync(string instructions, SurveyDefinition survey, CancellationToken cancellationToken)
    {
        var schema = _schemaBuilder.BuildDefinition().Build();
        var output = await _completer.CompleteAsync(
            SurveysAIConstants.Templates.DraftSurvey,
            new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                ["Schema"] = JsonSerializer.Serialize(schema),
                ["ControlTypes"] = string.Join(", ", _registry.GetControls().Select(control => control.Name)),
                ["Continues"] = survey is not null,
            },
            Input(instructions.Length > MaxInstructionsLength ? instructions[..MaxInstructionsLength] : instructions, survey),
            cancellationToken);

        if (output is null)
        {
            return (null, NoModel);
        }

        var definition = Read(output, schema);

        return (definition, definition is null ? InvalidDraft : null);
    }

    private async Task<SurveyDraftResult> DescribeAsync(Survey survey, SurveyDefinition draft, SurveyDefinition written, string instructions, CancellationToken cancellationToken)
    {
        var validation = await _validator.ValidateAsync(survey, draft, cancellationToken);

        return new SurveyDraftResult
        {
            Survey = survey,
            Pages = written.Pages.Count,
            Questions = written.Pages.Sum(page => page.Questions.Count),
            InstructionsCut = instructions.Length > MaxInstructionsLength,
            Messages = validation.Messages,
        };
    }

    // What the survey holds is data other people may have written, so it goes with the instructions and never into the
    // system prompt. It is one line of JSON, so no text in it can pass for a heading.
    private static string Input(string instructions, SurveyDefinition survey)
        => survey is null ? instructions : $"## The survey so far\n\n{Outline(survey)}\n\n## Instructions\n\n{instructions}";

    // What the rules, piping, branches and scoring of new pages can refer to.
    private static string Outline(SurveyDefinition survey)
        => new JsonObject
        {
            ["Title"] = survey.Title,
            ["Pages"] = new JsonArray(survey.Pages.Select(page => (JsonNode)new JsonObject
            {
                ["Id"] = page.Id,
                ["Name"] = page.Name,
                ["Title"] = page.Title,
                ["Questions"] = new JsonArray(page.Questions.Select(question => (JsonNode)new JsonObject
                {
                    ["Id"] = question.Id,
                    ["Name"] = question.Name,
                    ["ControlType"] = question.ControlType,
                    ["Title"] = question.Title,
                    ["Choices"] = new JsonArray(question.Choices.Select(choice => (JsonNode)new JsonObject { ["Id"] = choice.Id, ["Text"] = choice.Text }).ToArray()),
                    ["Rows"] = new JsonArray(question.Rows.Select(row => (JsonNode)new JsonObject { ["Id"] = row.Id, ["Text"] = row.Text }).ToArray()),
                }).ToArray()),
            }).ToArray()),
            ["Endings"] = new JsonArray(survey.Endings.Select(ending => (JsonNode)new JsonObject
            {
                ["Id"] = ending.Id,
                ["Name"] = ending.Name,
                ["Title"] = ending.Title,
                ["Message"] = ending.Message,
                ["Outcome"] = ending.Outcome.ToString(),
            }).ToArray()),
            ["Variables"] = new JsonArray(survey.Variables.Select(variable => (JsonNode)new JsonObject
            {
                ["Name"] = variable.Name,
                ["Kind"] = variable.Kind.ToString(),
                ["Formula"] = variable.Formula,
            }).ToArray()),
            ["Scored"] = survey.Scoring?.Enabled == true,
            ["ScoreCategories"] = JsonSerializer.SerializeToNode(survey.ScoreCategories, _definitionOptions),
            ["ScoreBands"] = JsonSerializer.SerializeToNode(survey.ScoreBands, _definitionOptions),
            ["Quotas"] = JsonSerializer.SerializeToNode(survey.Quotas, _definitionOptions),
        }.ToJsonString();

    /// <summary>
    /// Gets the kind a drafted survey takes. The tool's schema offers the built-in kinds only, and the model's value is
    /// checked here rather than trusted: anything else drafts a survey.
    /// </summary>
    /// <param name="kind">The kind the tool was given.</param>
    /// <returns>A built-in kind.</returns>
    public static string DraftKind(string kind)
    {
        var trimmed = kind?.Trim();

        return SurveyKinds.IsBuiltIn(trimmed) ? trimmed : SurveyKinds.Survey;
    }

    /// <summary>
    /// Reads a definition from a model's answer when it follows the schema.
    /// </summary>
    /// <param name="output">The model's answer.</param>
    /// <param name="schema">The definition schema.</param>
    /// <returns>The definition, or <see langword="null"/>.</returns>
    public static SurveyDefinition Read(string output, JsonSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);

        var json = SurveysAIJson.ReadObject(output);

        if (json is null)
        {
            return null;
        }

        try
        {
            // A model writes null for what it leaves out. A list that is null would fail later, so it takes its default
            // instead.
            var element = JsonSerializer.SerializeToElement(WithoutNulls(JsonSerializer.SerializeToElement(json)));

            if (!schema.Evaluate(element, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid)
            {
                return null;
            }

            var definition = element.Deserialize<SurveyDefinition>(_definitionOptions);

            // A draft with no questions is no draft: answering null sends the model's mistake back to it, so it can write the
            // questions it left out.
            return definition?.Pages is { Count: > 0 } pages && pages.Any(page => page.Questions.Count > 0 || page.Pools.Count > 0) ? definition : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Copies JSON without its nulls. It reads elements, not nodes: a JsonObject throws when a model names a property twice,
    // where the last value counts.
    private static JsonNode WithoutNulls(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var item = new JsonObject();

                foreach (var property in element.EnumerateObject().Where(property => property.Value.ValueKind != JsonValueKind.Null))
                {
                    item[property.Name] = WithoutNulls(property.Value);
                }

                return item;

            case JsonValueKind.Array:
                return new JsonArray(element.EnumerateArray().Where(value => value.ValueKind != JsonValueKind.Null).Select(WithoutNulls).ToArray());

            default:
                return JsonValue.Create(element);
        }
    }
}
