using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core.Telemetry;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Recipes.Core.Services;
using Json.Schema;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Represents the import recipe base tool. A recipe can enable features, which reloads the site, so a recipe imported
/// during a request runs right after it, once the answer is complete: the tool checks what it can before that and says
/// that the recipe was queued, not imported.
/// </summary>
public abstract class ImportRecipeBaseTool : AIFunction
{
    private const string RecipeSchemaInstruction = $"If the 'getOrchardCoreRecipeJsonSchema' tool is available, call it first to fetch the current Orchard Core recipe schema before building the recipe JSON.";

    protected readonly static JsonSerializerOptions RecipeSerializerOptions = new(JOptions.Default)
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    $$"""
    {
      "type": "object",
      "properties": {
        "recipe": {
          "description": "The Orchard Core recipe to import, as a JSON object with a steps array. Send the object itself, not text that holds JSON. {{RecipeSchemaInstruction}}"
        }
      },
      "required": [
        "recipe"
      ],
      "additionalProperties": false
    }
    """);

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<ImportRecipeBaseTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        if (!TryGetRecipe(arguments, out var recipe))
        {
            logger.LogWarning("AI tool '{ToolName}' missing required argument 'recipe'.", Name);
            RecordImport(AIModuleTelemetry.ModeInline, AIModuleTelemetry.OutcomeInvalid);

            return ValueTask.FromResult<object>(MissingArgument());
        }

        return ProcessRecipeAsync(arguments.Services, recipe, logger, cancellationToken);
    }

    /// <summary>
    /// Reads the <c>recipe</c> argument, which a model sends as a JSON object or as text that holds one. A policy that looks
    /// at the recipe reads it here too, so it never sees less than the tool does.
    /// </summary>
    /// <param name="arguments">The arguments of the tool invocation.</param>
    /// <param name="recipe">The JSON of the recipe.</param>
    /// <returns><see langword="true"/> when a recipe is given.</returns>
    public static bool TryGetRecipe(AIFunctionArguments arguments, out string recipe)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (arguments.TryGetFirstString("recipe", out recipe))
        {
            return true;
        }

        recipe = arguments.TryGetFirst("recipe", out var value)
            ? value switch
            {
                JsonElement { ValueKind: JsonValueKind.Object } element => element.GetRawText(),
                JsonObject node => node.ToJsonString(),
                _ => null,
            }
            : null;

        return recipe is not null;
    }

    protected static string MissingArgument(string name = "recipe")
    {
        return $"Unable to find a '{name}' argument in the arguments parameter.";
    }

    protected static ValueTask<object> ProcessRecipeAsync(IServiceProvider services, string json, ILogger logger, CancellationToken cancellationToken)
        => ProcessRecipeAsync(services, json, logger, allowedSteps: null, cancellationToken);

    /// <summary>
    /// Validates and imports a recipe that may contain only the named steps.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="json">The recipe.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="allowedSteps">
    /// The names of the steps the recipe may contain, or <see langword="null"/> for any step. A tool that writes one
    /// kind of record names its own steps: a recipe runs every step it carries, so without the list the rule of the tool
    /// would cover a Roles, Users or settings step too.
    /// </param>
    /// <param name="cancellationToken">The cancellation token.</param>
    protected static async ValueTask<object> ProcessRecipeAsync(IServiceProvider services, string json, ILogger logger, IReadOnlyCollection<string> allowedSteps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services, nameof(services));

        var recipeExecutionService = services.GetRequiredService<RecipeExecutionService>();
        var recipeSchemaService = services.GetRequiredService<RecipeSchemaService>();

        if (!TryParseRecipe(json, out var data, out var error))
        {
            logger.LogWarning("AI tool recipe import failed: the recipe is not valid JSON.");
            RecordImport(AIModuleTelemetry.ModeInline, AIModuleTelemetry.OutcomeInvalid);

            return $"Invalid recipe format. Nothing was imported: the recipe is not valid JSON. {error}";
        }

        var rootSchema = await recipeSchemaService.GetRecipeSchemaAsync(cancellationToken);

        if (data is null)
        {
            logger.LogWarning("AI tool recipe import failed: recipe payload could not be deserialized.");
            RecordImport(AIModuleTelemetry.ModeInline, AIModuleTelemetry.OutcomeInvalid);

            return "Invalid recipe format. The recipe payload could not be deserialized.";
        }

        if (allowedSteps is not null && !HasOnlySteps(data, allowedSteps))
        {
            logger.LogWarning("AI tool recipe import refused: the recipe has a step the tool may not run.");
            RecordImport(AIModuleTelemetry.ModeInline, AIModuleTelemetry.OutcomeInvalid);

            return $"This tool can only import a recipe whose steps are: {string.Join(", ", allowedSteps)}.";
        }

        // Orchard's recipe executor evaluates a value shaped like [js: ...] or [file: ...] anywhere in the recipe (each
        // step and the variables) before a step runs, and those scripts can read the shell configuration and create,
        // change or delete content. The step list alone would let a narrower permission run them.
        if (allowedSteps is not null && HasDirective(data))
        {
            logger.LogWarning("AI tool recipe import refused: the recipe has a script or file directive.");
            RecordImport(AIModuleTelemetry.ModeInline, AIModuleTelemetry.OutcomeInvalid);

            return "This tool can't import a recipe with a script or file directive such as [js: ...] or [file: ...]. Write every value as plain text.";
        }

        var result = rootSchema.Evaluate(JsonSerializer.SerializeToElement(data, RecipeSerializerOptions), new EvaluationOptions()
        {
            OutputFormat = OutputFormat.List,
        });

        if (!result.IsValid)
        {
            logger.LogWarning("AI tool recipe import failed: invalid recipe format.");
            RecordImport(AIModuleTelemetry.ModeInline, AIModuleTelemetry.OutcomeInvalid);

            var schemaStructure = JsonSerializer.Serialize(rootSchema);

            return
            $"""
            Invalid recipe format. Nothing was imported.
            {DescribeErrors(result)}
            The recipe must match the expected schema shown below.
            {RecipeSchemaInstruction}
            Please generate a valid recipe and try again:
            {schemaStructure}
            """;
        }

        if (ShellScope.Current is null)
        {
            if (await ExecuteAndRecordAsync(recipeExecutionService, data, AIModuleTelemetry.ModeInline))
            {
                logger.LogInformation("AI tool recipe import completed successfully.");

                return "Recipe was successfully imported";
            }

            logger.LogWarning("AI tool recipe import failed: error occurred during execution.");

            return "Error occurred while trying to import the recipe.";
        }

        var serializedRecipe = JsonSerializer.Serialize(data, RecipeSerializerOptions);

        // Counted when it runs, with how it really ended: the tool has already answered by then.
        DeferredWork.Add("ai_recipe_import", scope => ExecuteDeferredRecipeAsync(scope, serializedRecipe));

        logger.LogInformation("AI tool recipe import scheduled for deferred execution.");

        return GetQueuedMessage(data, recipeSchemaService);
    }

    // The most errors named, so a recipe that is wrong everywhere doesn't fill the model's context.
    private const int MaxErrors = 10;

    private static string DescribeErrors(EvaluationResults result)
    {
        // The schema tells steps apart with an 'if' for each one, and those of the other steps fail as they should.
        var failed = (result.Details ?? [])
            .Where(detail => detail.Errors?.Count > 0 && !$"{detail.EvaluationPath}/".Contains("/if/", StringComparison.Ordinal))
            .Select(detail => (Location: detail.InstanceLocation.ToString(), Messages: detail.Errors.Values))
            .ToArray();

        // What holds a wrong value is wrong too, and says less.
        var errors = failed
            .Where(detail => !failed.Any(other => other.Location.StartsWith(detail.Location + "/", StringComparison.Ordinal)))
            .SelectMany(detail => detail.Messages.Select(message => $"- {(detail.Location.Length > 0 ? detail.Location : "/")}: {message}"))
            .Distinct(StringComparer.Ordinal)
            .Take(MaxErrors)
            .ToArray();

        return errors.Length == 0 ? string.Empty : $"What is wrong:{Environment.NewLine}{string.Join(Environment.NewLine, errors)}";
    }

    private static bool TryParseRecipe(string json, out JsonObject recipe, out string error)
    {
        recipe = null;
        error = null;

        try
        {
            recipe = JsonSerializer.Deserialize<JsonNode>(json, RecipeSerializerOptions) as JsonObject;

            // The members are read on first use, which is when a member given twice is refused.
            _ = recipe?.Count;

            return true;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            error = ex.Message;

            return false;
        }
    }

    // A step name that isn't listed isn't refused: an earlier step of the recipe may enable the feature that runs it, and a
    // module may run a step without describing it. Orchard Core skips a step nothing runs without an error, so the answer
    // names it.
    private static string GetQueuedMessage(JsonObject recipe, RecipeSchemaService recipeSchemaService)
    {
        var knownSteps = recipeSchemaService.GetStepNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknownSteps = (recipe["steps"] as JsonArray ?? [])
            .Select(step => step?["name"]?.ToString())
            .Where(name => !string.IsNullOrEmpty(name) && !knownSteps.Contains(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var message = "The recipe was queued, not imported yet. It runs right after this turn, so don't say that it was imported. " +
            "A failure is not reported here: it is written to the site's log. To confirm the result, read what the recipe changes in a later turn.";

        return unknownSteps.Length == 0
            ? message
            : $"{message} No enabled feature describes these steps, and a step that no feature runs is skipped without an error: '{string.Join("', '", unknownSteps)}'. Check their names and features.";
    }

    private static bool HasOnlySteps(JsonObject recipe, IReadOnlyCollection<string> allowedSteps)
    {
        if (recipe["steps"] is not JsonArray steps)
        {
            return true;
        }

        foreach (var step in steps)
        {
            var name = (step as JsonObject)?["name"] is JsonValue value && value.TryGetValue<string>(out var text)
                ? text
                : null;

            if (name is null || !allowedSteps.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasDirective(JsonNode node)
        => node switch
        {
            JsonObject properties => properties.Any(property => HasDirective(property.Value)),
            JsonArray items => items.Any(HasDirective),
            JsonValue value => value.TryGetValue<string>(out var text) && IsDirective(text),
            _ => false,
        };

    // The test of the pinned Orchard Core's RecipeExecutor.EvaluateJsonTreeAsync: a value that starts with '[', ends with
    // ']' and has only letters between the '[' and its first ':' is evaluated as a script.
    private static bool IsDirective(string text)
    {
        if (text is null || !text.StartsWith('[') || !text.EndsWith(']'))
        {
            return false;
        }

        var colon = text.IndexOf(':');

        return colon > 0 && text.AsSpan(1, colon - 1).ToString().All(char.IsLetter);
    }

    private static async Task ExecuteDeferredRecipeAsync(ShellScope scope, string serializedRecipe)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(serializedRecipe);

        var recipe = JsonSerializer.Deserialize<JsonObject>(serializedRecipe, RecipeSerializerOptions);
        if (recipe is null)
        {
            return;
        }

        var recipeExecutionService = scope.ServiceProvider.GetRequiredService<RecipeExecutionService>();

        if (!await ExecuteAndRecordAsync(recipeExecutionService, recipe, AIModuleTelemetry.ModeDeferred))
        {
            AICoreLog.DeferredRecipeImportFailed(scope.ServiceProvider.GetRequiredService<ILogger<ImportRecipeBaseTool>>());
        }
    }

    private static async Task<bool> ExecuteAndRecordAsync(RecipeExecutionService recipeExecutionService, JsonObject recipe, string mode)
    {
        bool succeeded;

        try
        {
            succeeded = await recipeExecutionService.ExecuteRecipeAsync(recipe);
        }
        catch (Exception ex)
        {
            RecordImport(mode, CrestAppsOrchardCoreTelemetry.GetOutcome(ex));

            throw;
        }

        RecordImport(mode, succeeded ? CrestAppsOrchardCoreTelemetry.OutcomeOk : CrestAppsOrchardCoreTelemetry.OutcomeError);

        return succeeded;
    }

    private static void RecordImport(string mode, string outcome)
    {
        AIModuleTelemetry.Add(AIModuleTelemetry.RecipeImports, new TagList
        {
            { AIModuleTelemetry.ModeTag, mode },
            { CrestAppsOrchardCoreTelemetry.OutcomeTag, outcome },
        });
    }
}
