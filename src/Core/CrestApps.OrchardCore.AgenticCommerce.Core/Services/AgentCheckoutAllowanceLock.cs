using OrchardCore.Locking;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// A platform's allowance of open checkouts and carts, counted and held under its lock until this is disposed, from
/// <see cref="AgentCheckoutAllowance.EnterAllowanceAsync"/>.
/// </summary>
public sealed class AgentCheckoutAllowanceLock : IAsyncDisposable
{
    private ILocker _locker;

    internal AgentCheckoutAllowanceLock(ILocker locker, bool isFull)
    {
        _locker = locker;
        IsFull = isFull;
    }

    /// <summary>
    /// Gets a value indicating whether the platform may not open another checkout or cart now: it has as many open as it
    /// may, or another request was opening one and the lock could not be taken in time.
    /// </summary>
    public bool IsFull { get; }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_locker is { } locker)
        {
            _locker = null;
            await locker.DisposeAsync();
        }
    }
}
