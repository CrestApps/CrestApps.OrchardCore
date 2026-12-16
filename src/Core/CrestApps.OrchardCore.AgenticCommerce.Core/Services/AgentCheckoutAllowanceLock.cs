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
    /// Gets a value indicating whether the lock could not be taken in time, because other requests were opening checkouts
    /// or carts for the platform. Nothing was counted: the caller should answer "busy, try again", not "too many".
    /// </summary>
    public bool IsBusy
        => _locker is null && !IsFull;

    /// <summary>
    /// Gets a value indicating whether the platform has as many checkouts and carts open as it may.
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
