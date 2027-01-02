using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Starts a workflow when an address's OAuth sign-in stops working.
/// </summary>
[Feature(EmailChannelConstants.Features.OAuth)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class OAuthWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddActivity<EmailSignInStoppedEvent, EmailEventDisplayDriver<EmailSignInStoppedEvent>>();
}
