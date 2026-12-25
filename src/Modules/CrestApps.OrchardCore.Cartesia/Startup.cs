using CrestApps.Core.AI.Cartesia;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Cartesia.Drivers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Cartesia;

/// <summary>
/// Registers the Cartesia speech provider: text-to-speech, speech recognition and its voice library.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAICartesia();

        // A deployment that names no address and one that names this address are on the same server.
        services.Configure<AIDeploymentAddressOptions>(options => options.DefaultAddresses[CartesiaConstants.ClientName] = CartesiaConstants.DefaultEndpoint);

        // The speech client calls the deployment's endpoint, which an administrator may type; it refuses the site's own
        // network at connect.
        services.AddAIEgressGuards();

        services.AddDisplayDriver<AIDeployment, CartesiaDeploymentDisplayDriver>();
    }
}
