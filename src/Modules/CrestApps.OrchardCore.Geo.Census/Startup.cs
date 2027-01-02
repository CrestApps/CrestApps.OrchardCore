using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Geo.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Geo.Census;

/// <summary>
/// Registers the geocoder of the U.S. Census Bureau as the provider of an address's areas.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddEgressGuardedHttpClient(CensusAddressAreaProvider.HttpClientName, client =>
            {
                client.BaseAddress = new Uri("https://geocoding.geo.census.gov/");
                client.Timeout = TimeSpan.FromSeconds(60);
            })
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.DisableForUnsafeHttpMethods();
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(25);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(55);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
            });

        services.AddScoped<IAddressAreaProvider, CensusAddressAreaProvider>();
    }
}
