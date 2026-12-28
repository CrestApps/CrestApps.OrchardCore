using System.Text.Json.Nodes;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Core.Recipes;

/// <summary>
/// Reads the settings a recipe's <c>Settings</c> step brings.
/// </summary>
public static class SettingsStepExtensions
{
    private const string SettingsStepName = "Settings";

    /// <summary>
    /// Gets a group of site settings a <c>Settings</c> step brings, ignoring the letter case of its name. The site finds
    /// stored settings the same way, so the step replaces them in whichever case it writes the name.
    /// </summary>
    /// <param name="context">The step.</param>
    /// <param name="name">The name of the settings.</param>
    /// <returns>The settings, or <see langword="null"/> when the step has another name or doesn't bring them.</returns>
    public static JsonNode GetSettings(this RecipeExecutionContext context, string name)
        => string.Equals(context?.Name, SettingsStepName, StringComparison.OrdinalIgnoreCase)
            ? context.Step?.FirstOrDefault(property => property.Value is not null && string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value
            : null;
}
