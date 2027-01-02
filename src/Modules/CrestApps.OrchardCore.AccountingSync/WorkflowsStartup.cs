using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.AccountingSync;

[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AccountingDocumentExportedEvent, AccountingSyncEventDisplayDriver<AccountingDocumentExportedEvent>>();
        services.AddActivity<AccountingPaymentImportedEvent, AccountingSyncEventDisplayDriver<AccountingPaymentImportedEvent>>();
        services.AddActivity<AccountingSyncFailedEvent, AccountingSyncEventDisplayDriver<AccountingSyncFailedEvent>>();
        services.AddActivity<AccountingMappingChangedEvent, AccountingSyncEventDisplayDriver<AccountingMappingChangedEvent>>();
        services.AddActivity<ExportToAccountingTask, AccountingSyncTaskDisplayDriver<ExportToAccountingTask>>();
        services.AddActivity<RetryAccountingSyncTask, AccountingSyncTaskDisplayDriver<RetryAccountingSyncTask>>();
        services.AddAccountingSyncObserver<AccountingSyncWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AccountingMapping>, AccountingMappingWorkflowHandler>());
    }
}
