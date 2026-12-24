using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Core.Recipes;

namespace CrestApps.OrchardCore.Agreements.Recipes;

/// <summary>
/// Creates or updates agreement types by id.
/// </summary>
internal sealed class AgreementTypesRecipeStep : CatalogRecipeStep<AgreementType>
{
    public const string RecipeStepName = "AgreementTypes";

    public const string EntriesName = "AgreementTypes";

    public AgreementTypesRecipeStep(ICatalogManager<AgreementType> manager)
        : base(RecipeStepName, EntriesName, manager)
    {
    }
}