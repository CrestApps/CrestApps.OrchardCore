using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>
/// Creates or updates expense reports with their items, matched by <c>ItemId</c>.
/// </summary>
internal sealed class ExpenseReportsRecipeStep : CatalogRecipeStep<ExpenseReport>
{
    public ExpenseReportsRecipeStep(ICatalogManager<ExpenseReport> manager)
        : base(ExpensesConstants.RecipeSteps.Reports, ExpensesRecipeEntries.Reports, manager)
    {
    }
}
