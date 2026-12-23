using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Tells one observer of one change.
/// </summary>
public sealed class BankDebitWorkHandler : ILeasedWorkHandler<BankDebitWork>
{
    // An observer whose feature is off is kept for a while, in case the feature comes back: it may keep an invoice's state.
    private static readonly TimeSpan _keepMissingObserver = TimeSpan.FromDays(30);

    private readonly IBankDebitStore _store;
    private readonly IEnumerable<IBankDebitObserver> _observers;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitWorkHandler"/> class.
    /// </summary>
    /// <param name="store">The debits.</param>
    /// <param name="observers">The observers.</param>
    /// <param name="clock">The clock.</param>
    public BankDebitWorkHandler(IBankDebitStore store, IEnumerable<IBankDebitObserver> observers, IClock clock)
    {
        _store = store;
        _observers = observers;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(BankDebitWork work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        var debit = await _store.ReloadAsync(work.DebitId, cancellationToken);

        if (debit is null)
        {
            return LeasedWorkOutcome.Done;
        }

        var observer = _observers.FirstOrDefault(candidate => string.Equals(candidate.GetType().FullName, work.Observer, StringComparison.Ordinal));

        if (observer is null)
        {
            var reason = $"The observer '{work.Observer}' isn't available. Its feature may be off.";

            return _clock.UtcNow - work.CreatedUtc > _keepMissingObserver
                ? LeasedWorkOutcome.GiveUp(reason)
                : LeasedWorkOutcome.Wait(reason);
        }

        await observer.OnChangedAsync(new BankDebitChange { Debit = debit, Kind = work.Kind, Actor = work.Actor }, cancellationToken);

        return LeasedWorkOutcome.Done;
    }
}
