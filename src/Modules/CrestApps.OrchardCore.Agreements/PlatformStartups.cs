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
        services.AddActivity<AgreementCreatedEvent, AgreementEventDisplayDriver<AgreementCreatedEvent>>();
        services.AddActivity<AgreementUpdatedEvent, AgreementEventDisplayDriver<AgreementUpdatedEvent>>();
        services.AddActivity<AgreementDeletedEvent, AgreementEventDisplayDriver<AgreementDeletedEvent>>();
        services.AddActivity<AgreementStatusChangedEvent, AgreementEventDisplayDriver<AgreementStatusChangedEvent>>();
        services.AddActivity<AgreementActivatedEvent, AgreementEventDisplayDriver<AgreementActivatedEvent>>();
        services.AddActivity<AgreementSuspendedEvent, AgreementEventDisplayDriver<AgreementSuspendedEvent>>();
        services.AddActivity<AgreementExpiringEvent, AgreementEventDisplayDriver<AgreementExpiringEvent>>();
        services.AddActivity<AgreementExpiredEvent, AgreementEventDisplayDriver<AgreementExpiredEvent>>();
        services.AddActivity<AgreementRenewedEvent, AgreementEventDisplayDriver<AgreementRenewedEvent>>();
        services.AddActivity<AgreementAmendedEvent, AgreementEventDisplayDriver<AgreementAmendedEvent>>();
        services.AddActivity<AgreementThresholdReachedEvent, AgreementEventDisplayDriver<AgreementThresholdReachedEvent>>();
        services.AddActivity<AgreementExhaustedEvent, AgreementEventDisplayDriver<AgreementExhaustedEvent>>();
        services.AddActivity<AgreementToppedUpEvent, AgreementEventDisplayDriver<AgreementToppedUpEvent>>();
        services.AddActivity<AgreementMilestoneBillableEvent, AgreementEventDisplayDriver<AgreementMilestoneBillableEvent>>();
        services.AddActivity<ChangeAgreementStatusTask, AgreementTaskDisplayDriver<ChangeAgreementStatusTask>>();
        services.AddActivity<RenewAgreementTask, AgreementTaskDisplayDriver<RenewAgreementTask>>();
        services.AddActivity<TopUpAgreementTask, AgreementTaskDisplayDriver<TopUpAgreementTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Agreement>, AgreementWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CrestApps.OrchardCore.Agreements.Services.IAgreementObserver, AgreementWorkflowObserver>());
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
            .AddWorkflowActivitySchema<AgreementTypeDeletedEventSchema>()
            .AddWorkflowActivitySchema<AgreementCreatedEventSchema>()
            .AddWorkflowActivitySchema<AgreementUpdatedEventSchema>()
            .AddWorkflowActivitySchema<AgreementDeletedEventSchema>()
            .AddWorkflowActivitySchema<AgreementStatusChangedEventSchema>()
            .AddWorkflowActivitySchema<AgreementActivatedEventSchema>()
            .AddWorkflowActivitySchema<AgreementSuspendedEventSchema>()
            .AddWorkflowActivitySchema<AgreementExpiringEventSchema>()
            .AddWorkflowActivitySchema<AgreementExpiredEventSchema>()
            .AddWorkflowActivitySchema<AgreementRenewedEventSchema>()
            .AddWorkflowActivitySchema<AgreementAmendedEventSchema>()
            .AddWorkflowActivitySchema<AgreementThresholdReachedEventSchema>()
            .AddWorkflowActivitySchema<AgreementExhaustedEventSchema>()
            .AddWorkflowActivitySchema<AgreementToppedUpEventSchema>()
            .AddWorkflowActivitySchema<AgreementMilestoneBillableEventSchema>()
            .AddWorkflowActivitySchema<ChangeAgreementStatusTaskSchema>()
            .AddWorkflowActivitySchema<RenewAgreementTaskSchema>()
            .AddWorkflowActivitySchema<TopUpAgreementTaskSchema>();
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
        services.AddScoped<IAgreementsReportDataSet, AgreementMilestonesDataSet>();
        services.AddScoped<IAgreementsReportDataSet, AgreementAmendmentsDataSet>();
        services.AddScoped<IAgreementsReportDataSet, AgreementBalancesDataSet>();
    }
}
