using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.AI.Agent.Features;

/// <summary>
/// Keeps two running copies of a site from giving the same ID to two documents. A chat message that turns on a feature
/// restarts the site and goes on in the copy it started in, next to the new one. On SQLite each of them counts the IDs by
/// itself from what the database had when it started, so what the message saved after that failed or was lost.
/// </summary>
internal static class SharedDocumentIds
{
    // The highest ID any copy of a site gave out, by site and collection. It only goes up, so a new database under the same
    // name skips some IDs and nothing else.
    private static readonly ConcurrentDictionary<(string Tenant, string Collection), long> _highest = new();

    /// <summary>
    /// Has the document store of a site that is starting count together with its other copies. The databases that hand out IDs
    /// themselves need nothing.
    /// </summary>
    /// <param name="services">The services of the site.</param>
    public static ValueTask ShareAsync(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.GetService<IStore>()?.Configuration is { IdGenerator: DefaultIdGenerator own } configuration)
        {
            configuration.IdGenerator = new Generator(services.GetRequiredService<ShellSettings>().Name, own);
        }

        return ValueTask.CompletedTask;
    }

    private sealed class Generator : IIdGenerator
    {
        private readonly string _tenant;
        private readonly IIdGenerator _own;

        public Generator(string tenant, IIdGenerator own)
        {
            _tenant = tenant;
            _own = own;
        }

        public Task InitializeAsync(IStore store, CancellationToken cancellationToken = default)
            => _own.InitializeAsync(store, cancellationToken);

        public Task InitializeCollectionAsync(IConfiguration configuration, string collection, CancellationToken cancellationToken = default)
            => _own.InitializeCollectionAsync(configuration, collection, cancellationToken);

        public async Task<long> GetNextIdAsync(string collection, CancellationToken cancellationToken = default)
        {
            var id = await _own.GetNextIdAsync(collection, cancellationToken);

            return _highest.AddOrUpdate((_tenant, collection?.ToUpperInvariant() ?? string.Empty), id, (_, highest) => Math.Max(highest + 1, id));
        }
    }
}
