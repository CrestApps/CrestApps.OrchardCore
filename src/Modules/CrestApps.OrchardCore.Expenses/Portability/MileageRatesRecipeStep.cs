using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>
/// Creates or updates mileage rates, matched by <c>ItemId</c>.
/// </summary>
internal sealed class MileageRatesRecipeStep : CatalogRecipeStep<MileageRate>
{
    public MileageRatesRecipeStep(ICatalogManager<MileageRate> manager)
        : base(ExpensesConstants.RecipeSteps.MileageRates, ExpensesRecipeEntries.MileageRates, manager)
    {
    }
}
