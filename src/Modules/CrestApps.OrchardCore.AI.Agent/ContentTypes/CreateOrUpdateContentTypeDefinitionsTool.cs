using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Agent.ContentTypes;

/// <summary>
/// Represents the create or update content type definitions tool. The recipe is imported as the JSON import of the
/// Deployment admin imports one.
/// </summary>
public sealed class CreateOrUpdateContentTypeDefinitionsTool : ImportRecipeBaseTool
{
    public const string TheName = "applyContentTypeDefinitionFromRecipe";

    // A recipe runs every step it carries, so this tool is held to the content definition steps: without the list, it would
    // import a Roles, Users or settings step too.
    private static readonly string[] _allowedSteps = ["ContentDefinition", "ReplaceContentDefinition"];

    public override string Name => TheName;

    public override string Description => "Imports content type and part definitions from a JSON recipe. They exist only after this turn, so prefer saveContentType, which creates a content type with its parts and fields at once. Use this only to import a recipe the user gave. A NumericField needs NumericFieldSettings.Scale, 2 for prices, or it accepts whole numbers only.";

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<CreateOrUpdateContentTypeDefinitionsTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", TheName);
        }

        if (!TryGetRecipe(arguments, out var recipe))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: missing 'recipe' argument.", TheName);

            return MissingArgument();
        }

        List<string> prices = [];

        try
        {
            if (JsonNode.Parse(recipe) is JsonObject node && (prices = NumericFieldScale.AddToPrices(node)).Count > 0)
            {
                recipe = node.ToJsonString();
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            // The import says what is wrong with the recipe.
        }

        var result = await ProcessRecipeAsync(arguments.Services, recipe, logger, _allowedSteps, cancellationToken);

        if (prices.Count > 0)
        {
            result = $"{result}{Environment.NewLine}These price fields gave no Scale and take up to {NumericFieldScale.Default} decimals: {string.Join(", ", prices)}.";
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", TheName);
        }

        return result;
    }
}
