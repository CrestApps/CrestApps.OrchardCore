using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>
/// Creates or updates expense policies, matched by <c>ItemId</c>.
/// </summary>
internal sealed class ExpensePoliciesRecipeStep : CatalogRecipeStep<ExpensePolicy>
{
    public ExpensePoliciesRecipeStep(ICatalogManager<ExpensePolicy> manager)
        : base(ExpensesConstants.RecipeSteps.Policies, ExpensesRecipeEntries.Policies, manager)
    {
    }
}
