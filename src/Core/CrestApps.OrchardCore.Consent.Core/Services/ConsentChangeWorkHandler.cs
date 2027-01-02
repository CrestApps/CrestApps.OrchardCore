using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Consent.Core.Services;

/// <summary>
/// Tells one observer of one change.
/// </summary>
public sealed class ConsentChangeWorkHandler : ILeasedWorkHandler<ConsentChangeWork>
{
    // What an observer would take back has happened or was refused long before this.
    private static readonly TimeSpan _keepMissingObserver = TimeSpan.FromDays(7);

    private readonly IEnumerable<IConsentChangeObserver> _observers;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentChangeWorkHandler"/> class.
    /// </summary>
    /// <param name="observers">The observers.</param>
    /// <param name="clock">The clock.</param>
    public ConsentChangeWorkHandler(
        IEnumerable<IConsentChangeObserver> observers,
        IClock clock)
    {
        _observers = observers;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(ConsentChangeWork work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        var observer = _observers.FirstOrDefault(candidate => string.Equals(candidate.GetType().FullName, work.Observer, StringComparison.Ordinal));

        if (observer is null)
        {
            var reason = $"The observer '{work.Observer}' isn't available. Its feature may be off.";

            return _clock.UtcNow - work.Notice.HonoredUtc > _keepMissingObserver
                ? LeasedWorkOutcome.GiveUp(reason)
                : LeasedWorkOutcome.Wait(reason);
        }

        await observer.ConsentChangedAsync(work.Notice, cancellationToken);

        return LeasedWorkOutcome.Done;
    }
}
