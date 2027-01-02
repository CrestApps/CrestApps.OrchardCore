using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Expenses.Portability;
using CrestApps.OrchardCore.Projects;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Exports expense categories, policies, mileage rates and reports with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ExpenseCategoriesDeploymentSource, ExpenseCategoriesDeploymentStep, SummaryDeploymentStepDisplayDriver<ExpenseCategoriesDeploymentStep>>();
        services.AddDeployment<ExpensePoliciesDeploymentSource, ExpensePoliciesDeploymentStep, SummaryDeploymentStepDisplayDriver<ExpensePoliciesDeploymentStep>>();
        services.AddDeployment<MileageRatesDeploymentSource, MileageRatesDeploymentStep, SummaryDeploymentStepDisplayDriver<MileageRatesDeploymentStep>>();
        services.AddDeployment<ExpenseReportsDeploymentSource, ExpenseReportsDeploymentStep, SummaryDeploymentStepDisplayDriver<ExpenseReportsDeploymentStep>>();
    }
}
