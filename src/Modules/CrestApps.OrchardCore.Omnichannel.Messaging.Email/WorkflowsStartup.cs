using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;
using OrchardCore.Workflows.Helpers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Starts workflows when an inbound email is quarantined, released or dismissed, and releases or dismisses one from a task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<EmailQuarantinedEvent, EmailEventDisplayDriver<EmailQuarantinedEvent>>();
        services.AddActivity<QuarantinedEmailDecidedEvent, EmailEventDisplayDriver<QuarantinedEmailDecidedEvent>>();
        services.AddActivity<ReleaseQuarantinedEmailTask, EmailTaskDisplayDriver<ReleaseQuarantinedEmailTask>>();
        services.AddActivity<DismissQuarantinedEmailTask, EmailTaskDisplayDriver<DismissQuarantinedEmailTask>>();
        services.AddScoped<IEmailQuarantineObserver, EmailQuarantineWorkflowObserver>();
    }
}
