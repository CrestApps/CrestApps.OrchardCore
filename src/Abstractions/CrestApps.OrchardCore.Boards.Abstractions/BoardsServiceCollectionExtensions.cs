using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers board sources.
/// </summary>
public static class BoardsServiceCollectionExtensions
{
    /// <summary>
    /// Registers a board source: the records of a kind (tickets, tasks, opportunities) that boards can show as cards.
    /// The module that owns the records calls it, in a startup that requires the Boards feature.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="kind">The source's kind, kept on each board; the same as <see cref="IBoardSource.Kind"/>.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddBoardSource<TSource>(this IServiceCollection services, string kind)
        where TSource : class, IBoardSource
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBoardSource, TSource>());
        services.Configure<BoardOptions>(options => options.Sources[kind] = typeof(TSource));

        return services;
    }
}
