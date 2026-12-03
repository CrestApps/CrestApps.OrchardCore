using CrestApps.Core.Security;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Loads the key that hashes visitor addresses when the tenant starts. An Orchard Core tenant runs no hosted services,
/// so the loader CrestApps.Core starts with the application doesn't run here; without this, the first hash would wait
/// for the database.
/// </summary>
internal sealed class KeyedHashKeyTenantEvents : ModularTenantEvents
{
    private readonly IKeyedHasher _keyedHasher;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeyedHashKeyTenantEvents"/> class.
    /// </summary>
    /// <param name="keyedHasher">The keyed hasher.</param>
    /// <param name="logger">The logger.</param>
    public KeyedHashKeyTenantEvents(IKeyedHasher keyedHasher, ILogger<KeyedHashKeyTenantEvents> logger)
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
        catch (Exception ex) when (!ex.IsFatal())
        {
            // The hasher tries the database again when it next needs the key, so the tenant still starts.
            _logger.LogError(ex, "The key that hashes visitor addresses could not be loaded when the tenant started.");
        }
    }
}
