using CrestApps.OrchardCore.AI.Agent.Features;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Has the running copies of a site count document IDs together, since a message can turn on a feature and go on in the
/// copy it started in.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Features)]
public sealed class SharedDocumentIdsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Initialize(SharedDocumentIds.ShareAsync);
}
