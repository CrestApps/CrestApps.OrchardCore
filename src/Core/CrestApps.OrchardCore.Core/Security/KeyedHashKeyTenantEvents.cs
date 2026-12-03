using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundJobs;
using OrchardCore.Modules;
using CoreKeyedHasher = CrestApps.Core.Security.IKeyedHasher;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Loads the key of CrestApps.Core's <see cref="CoreKeyedHasher"/> once the tenant has started, which a hosted service
/// does for a plain host: a tenant runs no hosted services. While the tenant starts, its migrations still hold the
/// activation's transaction, and SQLite lets one writer in at a time, so a key store that opens its own session would wait
/// out the busy timeout and fail. The key is loaded just after the request that started the tenant ends instead; without
/// a request, the first hash loads it.
/// </summary>
internal sealed class KeyedHashKeyTenantEvents : ModularTenantEvents
{
    /// <summary>
    /// The name of the background job that loads the key.
    /// </summary>
    internal const string JobName = "load-keyed-hash-key";

    /// <inheritdoc/>
    public override Task ActivatedAsync()
        => HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(JobName, static async scope =>
        {
            try
            {
                await scope.ServiceProvider.GetRequiredService<CoreKeyedHasher>().EnsureKeyAsync();
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                // The hasher tries the database again when it next needs the key.
                scope.ServiceProvider.GetRequiredService<ILogger<KeyedHashKeyTenantEvents>>()
                    .LogError(ex, "The key of the keyed hashes could not be loaded after the tenant started.");
            }
        });
}
