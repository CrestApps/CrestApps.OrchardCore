using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace CrestApps.OrchardCore.RecipeSchemaExporter;

/// <summary>
/// Makes the root recipe schema point to the exported file of each step instead of repeating the step's schema.
/// </summary>
internal static class RecipeSchemaSplitter
{
    /// <summary>
    /// Replaces the schema of each step in the root recipe schema with a relative reference to the step's file.
    /// </summary>
    /// <param name="recipeSchema">The root recipe schema, which holds the schema of every step.</param>
    /// <param name="stepFiles">The file name of each step schema, by step name.</param>
    /// <returns>The root recipe schema with a <c>$ref</c> for each step.</returns>
    public static JsonNode ReferenceStepFiles(JsonSchema recipeSchema, IReadOnlyDictionary<string, string> stepFiles)
    {
        var root = JsonSerializer.SerializeToNode(recipeSchema);

        if (root?["properties"]?["steps"]?["items"]?["allOf"] is not JsonArray conditions)
        {
            throw new InvalidOperationException("The recipe schema has no list of step schemas to split.");
        }

        var unreferencedSteps = new HashSet<string>(stepFiles.Keys, StringComparer.OrdinalIgnoreCase);

        foreach (var condition in conditions)
        {
            // A step is told apart by its name, or by the casings of its name that recipes use.
            var name = condition["if"]?["properties"]?["name"];
            var stepName = (name?["const"] ?? name?["enum"]?[0])?.GetValue<string>();

            if (stepName is null || !stepFiles.TryGetValue(stepName, out var fileName))
            {
                throw new InvalidOperationException($"The recipe schema holds the step '{stepName}', which has no schema file.");
            }

            condition["then"] = new JsonObject
            {
                ["$ref"] = Uri.EscapeDataString(fileName),
            };

            unreferencedSteps.Remove(stepName);
        }

        if (unreferencedSteps.Count > 0)
        {
            throw new InvalidOperationException($"The recipe schema leaves out these steps: {string.Join(", ", unreferencedSteps)}.");
        }

        return root;
    }
}
