using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using CoreKeyedHasher = CrestApps.Core.Security.IKeyedHasher;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Loads the key of CrestApps.Core's <see cref="CoreKeyedHasher"/> when the tenant activates, which a hosted service does
/// for a plain host: a tenant runs no hosted services. A hash made on a synchronous path, such as the AI chat's rate
/// limiter partition, then never waits for the database.
/// </summary>
internal sealed class KeyedHashKeyTenantEvents : ModularTenantEvents
{
    private readonly CoreKeyedHasher _keyedHasher;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeyedHashKeyTenantEvents"/> class.
    /// </summary>
    /// <param name="keyedHasher">The keyed hasher.</param>
    /// <param name="logger">The logger.</param>
    public KeyedHashKeyTenantEvents(
        CoreKeyedHasher keyedHasher,
        ILogger<KeyedHashKeyTenantEvents> logger)
    {
        _keyedHasher = keyedHasher;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override async Task ActivatedAsync()
    {
        try
        {
            await _keyedHasher.EnsureKeyAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A database that isn't reachable yet must not stop the tenant from starting: a later hash loads the key.
            _logger.LogWarning(ex, "The key of the keyed hashes could not be loaded when the tenant started; a later hash will load it.");
        }
    }
}
