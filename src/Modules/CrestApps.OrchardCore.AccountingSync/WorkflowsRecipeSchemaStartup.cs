using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Workflows;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync;

[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AccountingDocumentExportedEventSchema>()
            .AddWorkflowActivitySchema<AccountingPaymentImportedEventSchema>()
            .AddWorkflowActivitySchema<AccountingSyncFailedEventSchema>()
            .AddWorkflowActivitySchema<AccountingMappingChangedEventSchema>()
            .AddWorkflowActivitySchema<ExportToAccountingTaskSchema>()
            .AddWorkflowActivitySchema<RetryAccountingSyncTaskSchema>();
    }
}
