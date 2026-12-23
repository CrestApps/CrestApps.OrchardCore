using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Theming.Deployments;
using CrestApps.OrchardCore.Theming.Models;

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
}
