using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Autoroute.Core.Indexes;
using OrchardCore.ContentManagement.Routing;
using YesSql;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Finds the content items that have an address, published or not.
/// </summary>
internal static class ContentItemRoutes
{
    /// <summary>
    /// Finds the content items whose address is a path. An unpublished one has its address already, and answers there once
    /// it is published.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="path">The path, with or without a slash at the start.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries, empty when nothing has the address or the site gives content no addresses.</returns>
    public static async Task<IReadOnlyList<AutoroutePartIndex>> FindAsync(IServiceProvider services, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        path = path?.Trim('/');

        // The entries are the service of the feature that has the index.
        if (string.IsNullOrEmpty(path) || services.GetService<IAutorouteEntries>() is null)
        {
            return [];
        }

        return (await services.GetRequiredService<YSession>()
            .QueryIndex<AutoroutePartIndex>(index => index.Path == path && (index.Published || index.Latest))
            .ListAsync(cancellationToken)).ToArray();
    }
}
