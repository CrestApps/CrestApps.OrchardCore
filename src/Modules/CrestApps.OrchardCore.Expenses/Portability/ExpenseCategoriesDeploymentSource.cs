using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Expenses.Models;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Expenses.Portability;

internal sealed class ExpenseCategoriesDeploymentSource : CatalogDeploymentSource<ExpenseCategoriesDeploymentStep, ExpenseCategory>
{
    public ExpenseCategoriesDeploymentSource(ICatalogManager<ExpenseCategory> manager)
        : base(ExpensesRecipeEntries.Categories, manager)
    {
    }
}
