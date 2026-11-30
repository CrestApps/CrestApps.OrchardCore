using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// A distributed cache held in memory whose reads finish a little later, as a network cache's do, so callers sent
/// together all read before any of them writes.
/// </summary>
internal sealed class SlowReadDistributedCache : IDistributedCache
{
    private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

    public byte[] Get(string key)
        => _inner.Get(key);

    public async Task<byte[]> GetAsync(string key, CancellationToken token = default)
    {
        var value = await _inner.GetAsync(key, token);
        await Task.Delay(20, token);

        return value;
    }

    public void Refresh(string key)
        => _inner.Refresh(key);

    public Task RefreshAsync(string key, CancellationToken token = default)
        => _inner.RefreshAsync(key, token);

    public void Remove(string key)
        => _inner.Remove(key);

    public Task RemoveAsync(string key, CancellationToken token = default)
        => _inner.RemoveAsync(key, token);

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        => _inner.Set(key, value, options);

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        => _inner.SetAsync(key, value, options, token);
}
