using CrestApps.OrchardCore.Banking.BankDebits.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Describes the workflow activities to CrestApps Recipes.
/// </summary>
[Feature(BankDebitsConstants.Features.BankDebits)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<BankDebitCreatedEventSchema>()
            .AddWorkflowActivitySchema<BankDebitTransmittedEventSchema>()
            .AddWorkflowActivitySchema<BankDebitClearedEventSchema>()
            .AddWorkflowActivitySchema<BankDebitReturnedEventSchema>()
            .AddWorkflowActivitySchema<CreateBankDebitBatchTaskSchema>();
    }
}
