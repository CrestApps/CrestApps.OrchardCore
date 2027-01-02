using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.AI.Suggestions.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Starts workflows when suggestions are written and decided, and rejects them from a task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AISuggestionCreatedEvent, AISuggestionEventDisplayDriver<AISuggestionCreatedEvent>>();
        services.AddActivity<AISuggestionAcceptedEvent, AISuggestionEventDisplayDriver<AISuggestionAcceptedEvent>>();
        services.AddActivity<AISuggestionRejectedEvent, AISuggestionEventDisplayDriver<AISuggestionRejectedEvent>>();
        services.AddActivity<AISuggestionAutoAppliedEvent, AISuggestionEventDisplayDriver<AISuggestionAutoAppliedEvent>>();
        services.AddActivity<AISuggestionUndoneEvent, AISuggestionEventDisplayDriver<AISuggestionUndoneEvent>>();
        services.AddActivity<RejectAISuggestionTask, RejectAISuggestionTaskDisplayDriver>();
        services.AddAISuggestionObserver<AISuggestionWorkflowObserver>();
    }
}
