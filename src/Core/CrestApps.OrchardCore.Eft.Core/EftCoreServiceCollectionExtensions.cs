using CrestApps.OrchardCore.Eft.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Eft;

/// <summary>
/// Registers the EFT library.
/// </summary>
public static class EftCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Canadian (CPA 005) file writer, once however many modules call it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddEftCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<ICpa005FileWriter, Cpa005FileWriter>();

        return services;
    }
}
