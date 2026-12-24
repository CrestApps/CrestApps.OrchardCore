using CrestApps.OrchardCore.Banking.AchOrigination.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// Starts workflows when a file is sent and when a return or a notice of change arrives, and applies returns from a task.
/// </summary>
[Feature(AchOriginationConstants.Features.AchOrigination)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AchFileTransmittedEvent, AchOriginationEventActivityDisplayDriver<AchFileTransmittedEvent>>();
        services.AddActivity<AchReturnReceivedEvent, AchOriginationEventActivityDisplayDriver<AchReturnReceivedEvent>>();
        services.AddActivity<AchNocReceivedEvent, AchOriginationEventActivityDisplayDriver<AchNocReceivedEvent>>();
        services.AddActivity<ApplyAchReturnsTask, ApplyAchReturnsTaskDisplayDriver>();
        services.AddAchOriginationObserver<AchOriginationWorkflowObserver>();
    }
}
