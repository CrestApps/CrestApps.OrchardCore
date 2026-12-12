using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Reports;
using CrestApps.OrchardCore.Agreements.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// Starts workflows when agreement types change.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AgreementTypeCreatedEvent, AgreementTypeEventDisplayDriver<AgreementTypeCreatedEvent>>();
        services.AddActivity<AgreementTypeUpdatedEvent, AgreementTypeEventDisplayDriver<AgreementTypeUpdatedEvent>>();
        services.AddActivity<AgreementTypeDeletedEvent, AgreementTypeEventDisplayDriver<AgreementTypeDeletedEvent>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AgreementType>, AgreementTypeWorkflowHandler>());
    }
}

/// <summary>
/// Describes the Agreements workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AgreementTypeCreatedEventSchema>()
            .AddWorkflowActivitySchema<AgreementTypeUpdatedEventSchema>()
            .AddWorkflowActivitySchema<AgreementTypeDeletedEventSchema>();
    }
}

/// <summary>
/// Gives Data Pipelines and the Report Builder the Agreements data source.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataSource<AgreementsReportDataSource>();
        services.AddScoped<IAgreementsReportDataSet, AgreementRegisterDataSet>();
        services.AddScoped<IAgreementsReportDataSet, AgreementTypesDataSet>();
        services.AddScoped<IAgreementsReportDataSet, AgreementRecurringLinesDataSet>();
    }
}
