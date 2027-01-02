using CrestApps.OrchardCore.Agreements.Invoicing.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// Describes the workflow events and the task to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AgreementPaymentSetupMissingEventSchema>()
            .AddWorkflowActivitySchema<AgreementPaymentSetupCompletedEventSchema>()
            .AddWorkflowActivitySchema<AgreementOverdueEventSchema>()
            .AddWorkflowActivitySchema<AgreementPaymentsCurrentEventSchema>()
            .AddWorkflowActivitySchema<CheckAgreementPaymentsTaskSchema>();
    }
}
