using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Theming.Deployments;
using CrestApps.OrchardCore.Theming.Models;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Theming.Recipes;

/// <summary>
/// Creates or updates color schemes. A scheme is matched by its id and then by its name, so a plan exported from one site
/// updates the built-in schemes of another rather than adding them again.
/// </summary>
internal sealed class ThemeSchemesStep : NamedCatalogRecipeStep<ThemeScheme>
{
    public ThemeSchemesStep(INamedCatalogManager<ThemeScheme> manager)
        : base(ThemeSchemesDeploymentStep.StepName, ThemeSchemesDeploymentStep.EntriesName, manager)
    {
    }

    protected override bool MatchByName => true;

    // Schemes are read as they were before the step, so an entry that updates the old default without a word about
    // IsDefault would still find it the default, and take that back from the new one.
    protected override Task HandleAsync(RecipeExecutionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var schemes = CatalogRecipeSections.Section(context.Step, ThemeSchemesDeploymentStep.EntriesName).ToArray();

        if (schemes.Any(IsDefault))
        {
            foreach (var scheme in schemes)
            {
                scheme.TryAdd(nameof(ThemeScheme.IsDefault), false);
            }
        }

        return base.HandleAsync(context);
    }

    private static bool IsDefault(JsonObject scheme)
        => scheme[nameof(ThemeScheme.IsDefault)] is JsonValue value && value.TryGetValue<bool>(out var isDefault) && isDefault;
}
