using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Expenses.Models;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Expenses.Portability;

internal sealed class MileageRatesDeploymentSource : CatalogDeploymentSource<MileageRatesDeploymentStep, MileageRate>
{
    public MileageRatesDeploymentSource(ICatalogManager<MileageRate> manager)
        : base(ExpensesRecipeEntries.MileageRates, manager)
    {
    }
}
