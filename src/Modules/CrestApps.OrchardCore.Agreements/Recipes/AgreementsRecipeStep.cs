using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Core.Recipes;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Agreements.Recipes;

/// <summary>
/// Creates or updates agreements, matched by <c>ItemId</c>. With nobody signed in, as while a site is set up, the site itself
/// does; otherwise it takes the permissions of whoever runs the recipe.
/// </summary>
internal sealed class AgreementsRecipeStep : CatalogRecipeStep<Agreement>
{
    public const string EntriesName = "Agreements";

    private readonly AgreementChanges _changes;

    public AgreementsRecipeStep(ICatalogManager<Agreement> manager, AgreementChanges changes)
        : base(AgreementsConstants.RecipeStepName, EntriesName, manager)
    {
        _changes = changes;
    }

    /// <inheritdoc/>
    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        using var asSite = _changes.ActAsSiteUnlessSignedIn();

        await base.HandleAsync(context);
    }
}
