using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Resources.Workflows;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Resources;

/// <summary>
/// Starts workflows when people link and unlink records, and links and unlinks them from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class RecordLinkWorkflowsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<RecordLinkCreatedEvent, RecordLinkEventDisplayDriver<RecordLinkCreatedEvent>>();
        services.AddActivity<RecordLinkRemovedEvent, RecordLinkEventDisplayDriver<RecordLinkRemovedEvent>>();
        services.AddActivity<LinkRecordsTask, RecordLinkTaskDisplayDriver<LinkRecordsTask>>();
        services.AddActivity<UnlinkRecordsTask, RecordLinkTaskDisplayDriver<UnlinkRecordsTask>>();
        services.AddRecordLinkObserver<RecordLinkWorkflowObserver>();
    }
}
