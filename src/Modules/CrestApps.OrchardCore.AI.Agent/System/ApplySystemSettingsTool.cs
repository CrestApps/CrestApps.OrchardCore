using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.AI.Agent.System;

/// <summary>
/// Applies site settings from a recipe whose steps are all Orchard Core's Settings step. Any other step is refused, so
/// this tool does not repeat <c>importOrchardCoreRecipe</c>, which imports a recipe of any steps (issue #1412).
/// </summary>
public sealed class ApplySystemSettingsTool : ImportRecipeBaseTool
{
    public const string TheName = "applySiteSettings";

    private const string SettingsStepName = "Settings";

    public override string Name => TheName;

    public override string Description => "Applies site settings from a recipe whose steps are all Settings steps (name 'Settings'). A recipe with any other step is refused; use importOrchardCoreRecipe for those.";

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        // Recipe import gate (review of PR 1334, F1 and F5): the recipe is imported as the JSON import of the Deployment
        // admin imports one and can hold any step, so the caller needs that page's permission.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, DeploymentPermissions.Import))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var logger = arguments.Services.GetRequiredService<ILogger<ApplySystemSettingsTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        if (!arguments.TryGetFirstString("recipe", out var recipe))
        {
            logger.LogWarning("AI tool '{ToolName}': missing 'recipe' argument.", Name);

            return MissingArgument();
        }

        if (OtherStepsOf(recipe) is { } problem)
        {
            return problem;
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return await ProcessRecipeAsync(arguments.Services, recipe, logger, cancellationToken);
    }

    // Returns why a recipe is refused: it isn't JSON, has no steps, or has a step other than Settings.
    internal static string OtherStepsOf(string recipe)
    {
        JsonNode node;

        try
        {
            node = JsonNode.Parse(recipe);
        }
        catch (JsonException)
        {
            return "Nothing was applied: the recipe is not valid JSON.";
        }

        if (node?["steps"] is not JsonArray { Count: > 0 } steps)
        {
            return "Nothing was applied: the recipe has no steps. Give a recipe with one or more Settings steps.";
        }

        var others = steps
            .Select(step => step?["name"] is JsonValue name && name.TryGetValue<string>(out var text) ? text : null)
            .Where(name => !string.Equals(name, SettingsStepName, StringComparison.OrdinalIgnoreCase))
            .Select(name => name ?? "(no name)")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return others.Length == 0
            ? null
            : $"Nothing was applied: applySiteSettings applies only Settings steps, and the recipe also has {string.Join(", ", others.Select(name => $"'{name}'"))}. Use importOrchardCoreRecipe for those, or updateSiteSettings to change one settings page.";
    }
}
