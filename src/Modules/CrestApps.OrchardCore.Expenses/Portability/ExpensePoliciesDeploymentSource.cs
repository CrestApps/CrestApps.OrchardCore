using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Expenses.Models;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Expenses.Portability;

internal sealed class ExpensePoliciesDeploymentSource : CatalogDeploymentSource<ExpensePoliciesDeploymentStep, ExpensePolicy>
{
    public ExpensePoliciesDeploymentSource(ICatalogManager<ExpensePolicy> manager)
        : base(ExpensesRecipeEntries.Policies, manager)
    {
    }
}
