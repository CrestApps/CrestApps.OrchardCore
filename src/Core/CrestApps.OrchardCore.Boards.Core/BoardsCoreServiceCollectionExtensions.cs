using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Core.Handlers;
using CrestApps.OrchardCore.Boards.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the board services.
/// </summary>
public static class BoardsCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the board store, its rules and the board service. Sources are added by the modules that own the records
    /// (<c>AddBoardSource&lt;T&gt;(kind)</c>).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddBoardsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCatalogManagers();
        services.TryAddScoped<BoardStore>();
        services.TryAddScoped<ICatalog<Board>>(provider => provider.GetRequiredService<BoardStore>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Board>, BoardHandler>());
        services.TryAddScoped<IBoardService, DefaultBoardService>();
        services.AddOptions<BoardOptions>();

        return services;
    }
}
