using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Expenses.Models;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Expenses.Portability;

internal sealed class ExpenseReportsDeploymentSource : CatalogDeploymentSource<ExpenseReportsDeploymentStep, ExpenseReport>
{
    public ExpenseReportsDeploymentSource(ICatalogManager<ExpenseReport> manager)
        : base(ExpensesRecipeEntries.Reports, manager)
    {
    }
}
