using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Registers time activity sources.
/// </summary>
public static class TimeActivitySourceServiceCollectionExtensions
{
    /// <summary>
    /// Adds a source of the work people did.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTimeActivitySource<TSource>(this IServiceCollection services)
        where TSource : class, ITimeActivitySource
        => services.AddScoped<ITimeActivitySource, TSource>();
}
