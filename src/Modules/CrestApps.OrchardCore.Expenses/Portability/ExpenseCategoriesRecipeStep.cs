using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>
/// Creates or updates expense categories, matched by <c>ItemId</c>, else by <c>Name</c>.
/// </summary>
internal sealed class ExpenseCategoriesRecipeStep : CatalogRecipeStep<ExpenseCategory>
{
    private readonly ExpenseCategoryStore _store;

    public ExpenseCategoriesRecipeStep(ICatalogManager<ExpenseCategory> manager, ExpenseCategoryStore store)
        : base(ExpensesConstants.RecipeSteps.Categories, ExpensesRecipeEntries.Categories, manager)
    {
        _store = store;
    }

    protected override async ValueTask<ExpenseCategory> FindExistingAsync(string id, JsonObject data)
        => !string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } category
            ? category
            : await _store.FindByNameAsync(ExpensesRecipeEntries.Text(data, nameof(ExpenseCategory.Name)));
}
