using CrestApps.OrchardCore.Seo.Audits;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers checks of the Advanced SEO page audit.
/// </summary>
public static class SeoCheckServiceCollectionExtensions
{
    /// <summary>
    /// Registers a check of the page audit.
    /// </summary>
    /// <typeparam name="TCheck">The check.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSeoCheck<TCheck>(this IServiceCollection services)
        where TCheck : class, ISeoCheck
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ISeoCheck, TCheck>();

        return services;
    }
}
