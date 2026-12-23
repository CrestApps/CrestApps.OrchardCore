using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Keeps options that hold a credential, as <see cref="OptionsCache{TOptions}"/> does, but builds them again a while after a
/// secret they name couldn't be read. A secret store that doesn't answer once would otherwise leave them without the
/// credential until the settings are saved or the tenant is reloaded.
/// </summary>
/// <remarks>
/// Register it with <see cref="SecretOptionsExtensions.AddSecretOptionsCache{TOptions}"/> and read the credential with
/// <see cref="SecretOptionsExtensions.ReadOptionsSecret{TOptions}"/>.
/// </remarks>
/// <typeparam name="TOptions">The options type.</typeparam>
public sealed class SecretOptionsCache<TOptions> : IOptionsMonitorCache<TOptions>
    where TOptions : class
{
    /// <summary>
    /// How long options without their credential are used before the secret is read again. It is not zero, so a store that is
    /// down isn't called each time the options are used.
    /// </summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private const long Never = long.MaxValue;

    private readonly OptionsCache<TOptions> _cache = new();
    private readonly IClock _clock;

    private long _retryAt = Never;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecretOptionsCache{TOptions}"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    public SecretOptionsCache(IClock clock)
    {
        _clock = clock;
    }

    /// <summary>
    /// Has the options built again after <see cref="RetryAfter"/>. Called while they are built, when a secret can't be read.
    /// </summary>
    public void RetryLater()
        => Interlocked.Exchange(ref _retryAt, (_clock.UtcNow + RetryAfter).Ticks);

    /// <inheritdoc/>
    public TOptions GetOrAdd(string name, Func<TOptions> createOptions)
    {
        var retryAt = Interlocked.Read(ref _retryAt);

        if (retryAt <= _clock.UtcNow.Ticks && Interlocked.CompareExchange(ref _retryAt, Never, retryAt) == retryAt)
        {
            _cache.Clear();
        }

        return _cache.GetOrAdd(name, createOptions);
    }

    /// <inheritdoc/>
    public bool TryAdd(string name, TOptions options)
        => _cache.TryAdd(name, options);

    /// <inheritdoc/>
    public bool TryRemove(string name)
        => _cache.TryRemove(name);

    /// <inheritdoc/>
    public void Clear()
        => _cache.Clear();
}
