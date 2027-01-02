using CrestApps.Core;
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
    /// Adds the board store and the board service. Sources are added by the modules that own the records
    /// (<c>AddBoardSource&lt;T&gt;(kind)</c>). The feature that imports boards registers their rules
    /// (<see cref="BoardHandler"/>), so a recipe and the editor check the same set.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddBoardsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCatalogManagers();
        services.TryAddScoped<BoardStore>();
        services.TryAddScoped<ICatalog<Board>>(provider => provider.GetRequiredService<BoardStore>());
        services.TryAddScoped<IBoardService, DefaultBoardService>();
        services.AddLazy<IEnumerable<IBoardSource>>();
        services.AddOptions<BoardOptions>();

        return services;
    }
}
