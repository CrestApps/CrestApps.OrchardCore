using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Registers what keeps AI endpoints off the site's own network.
/// </summary>
internal static class AIEgressServiceCollectionExtensions
{
    /// <summary>
    /// Adds the check an endpoint passes when it is saved and the guard its HTTP client applies at connect. Every model
    /// provider needs the AI feature, so their clients refuse the site's own network whichever other AI features are on, for
    /// the connections in the configuration files too.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The host operator's options, <see cref="AIEgressOptions.SectionName"/>.</param>
    public static IServiceCollection AddAIEgress(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AIEgressOptions>(configuration);
        services.AddScoped<IAIEndpointPolicy, AIEndpointPolicy>();

        return services.AddAIEgressGuards();
    }
}
