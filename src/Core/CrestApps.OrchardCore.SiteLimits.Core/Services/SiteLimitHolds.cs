using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteLimits.Core.Services;

/// <summary>
/// What was granted and is not saved yet, so that the meters can't see it. Every change is made under the lock of its kind.
/// </summary>
public sealed class SiteLimitHolds
{
    // Work that takes longer than this loses its hold, and no work that failed keeps one for longer.
    private static readonly TimeSpan _holdTime = TimeSpan.FromMinutes(2);

    private readonly IDistributedCache _cache;
    private readonly IClock _clock;
    private readonly string _prefix;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteLimitHolds"/> class.
    /// </summary>
    /// <param name="cache">The cache the servers of the site share.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="shellSettings">The settings of this tenant.</param>
    public SiteLimitHolds(IDistributedCache cache, IClock clock, ShellSettings shellSettings)
    {
        _cache = cache;
        _clock = clock;
        _prefix = $"SiteLimitHolds:{shellSettings.Name}:";
    }

    /// <summary>
    /// Returns how much others hold of a kind.
    /// </summary>
    /// <param name="kind">The kind of limit.</param>
    /// <param name="ownIds">The holds of whoever asks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<long> CountAsync(string kind, IReadOnlySet<string> ownIds, CancellationToken cancellationToken = default)
        => (await ReadAsync(kind, cancellationToken)).Where(hold => !ownIds.Contains(hold.Key)).Sum(hold => hold.Value.Amount);

    /// <summary>
    /// Holds an amount.
    /// </summary>
    /// <param name="kind">The kind of limit.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The id to let it go with.</returns>
    public async Task<string> AddAsync(string kind, long amount, CancellationToken cancellationToken = default)
    {
        var holds = await ReadAsync(kind, cancellationToken);
        var id = Guid.NewGuid().ToString("N");

        holds[id] = new Hold(amount, _clock.UtcNow + _holdTime);
        await WriteAsync(kind, holds, cancellationToken);

        return id;
    }

    /// <summary>
    /// Lets a hold go, because what it was for is saved or given up.
    /// </summary>
    /// <param name="kind">The kind of limit.</param>
    /// <param name="id">The id of the hold.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task RemoveAsync(string kind, string id, CancellationToken cancellationToken = default)
    {
        var holds = await ReadAsync(kind, cancellationToken);

        if (holds.Remove(id))
        {
            await WriteAsync(kind, holds, cancellationToken);
        }
    }

    private async Task<Dictionary<string, Hold>> ReadAsync(string kind, CancellationToken cancellationToken)
    {
        var stored = await _cache.GetAsync(GetKey(kind), cancellationToken);
        var holds = stored is null ? [] : JsonSerializer.Deserialize<Dictionary<string, Hold>>(stored) ?? [];
        var now = _clock.UtcNow;

        return holds.Where(hold => hold.Value.ExpiresUtc > now).ToDictionary(hold => hold.Key, hold => hold.Value);
    }

    private Task WriteAsync(string kind, Dictionary<string, Hold> holds, CancellationToken cancellationToken)
        => holds.Count == 0
            ? _cache.RemoveAsync(GetKey(kind), cancellationToken)
            : _cache.SetAsync(GetKey(kind), JsonSerializer.SerializeToUtf8Bytes(holds), new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = _holdTime }, cancellationToken);

    private string GetKey(string kind)
        => _prefix + kind.ToUpperInvariant();

    private sealed record Hold(long Amount, DateTime ExpiresUtc);
}
