using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.SiteLimits;

/// <summary>
/// Registers what a site counts.
/// </summary>
public static class SiteLimitsServiceCollectionExtensions
{
    /// <summary>
    /// Registers a meter, which gives a kind of limit its name and counts what is used of it. Register it behind
    /// <c>[RequireFeatures(SiteLimitsConstants.Feature)]</c>.
    /// </summary>
    /// <typeparam name="TMeter">The meter.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddSiteUsageMeter<TMeter>(this IServiceCollection services)
        where TMeter : class, ISiteUsageMeter
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddScoped<ISiteUsageMeter, TMeter>();
    }
}
