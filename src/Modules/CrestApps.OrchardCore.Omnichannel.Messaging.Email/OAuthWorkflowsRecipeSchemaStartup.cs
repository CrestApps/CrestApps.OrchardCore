using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Describes the OAuth sign-in's workflow event to CrestApps Recipes.
/// </summary>
[Feature(EmailChannelConstants.Features.OAuth)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class OAuthWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddWorkflowActivitySchema<EmailSignInStoppedEventSchema>();
}
