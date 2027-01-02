using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// What other modules say about a time entry: what it is charged to, its defaults, whether it may be kept or changed, and
/// which clock keeps a person's time.
/// </summary>
public sealed class TimeEntryRules
{
    private readonly IEnumerable<ITimeEntryChargeResolver> _chargeResolvers;
    private readonly IEnumerable<ITimeEntryDefaultsProvider> _defaultsProviders;
    private readonly IEnumerable<ITimeEntryLock> _locks;
    private readonly IEnumerable<ITimeEntryValidator> _validators;
    private readonly IEnumerable<IExternalTimeClock> _externalClocks;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeEntryRules"/> class.
    /// </summary>
    public TimeEntryRules(
        IEnumerable<ITimeEntryChargeResolver> chargeResolvers,
        IEnumerable<ITimeEntryDefaultsProvider> defaultsProviders,
        IEnumerable<ITimeEntryLock> locks,
        IEnumerable<ITimeEntryValidator> validators,
        IEnumerable<IExternalTimeClock> externalClocks)
    {
        _chargeResolvers = chargeResolvers;
        _defaultsProviders = defaultsProviders.OrderBy(provider => provider.Order).ToArray();
        _locks = locks;
        _validators = validators;
        _externalClocks = externalClocks;
    }

    /// <summary>
    /// Asks the charge resolvers what a new entry counts against, unless it already says. Called inside the lock and
    /// before the save that creates the entry, so the charge is the one in force when the time was logged.
    /// </summary>
    /// <param name="entry">The entry being created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ChargeAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        if (!entry.ChargedTo.IsEmpty || string.IsNullOrEmpty(entry.SourceRef))
        {
            return;
        }

        foreach (var resolver in _chargeResolvers)
        {
            var chargedTo = await resolver.ResolveAsync(entry, cancellationToken);

            if (!chargedTo.IsEmpty)
            {
                entry.ChargedTo = chargedTo;

                return;
            }
        }
    }

    /// <summary>
    /// Fills what a new entry doesn't say, its work role and stage, from the defaults providers: each value from the
    /// first provider, in order, that has one.
    /// </summary>
    /// <param name="entry">The entry being created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ApplyDefaultsAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        foreach (var provider in _defaultsProviders)
        {
            if (!string.IsNullOrEmpty(entry.WorkRoleId) && !string.IsNullOrEmpty(entry.StageId))
            {
                return;
            }

            if (await provider.GetDefaultsAsync(entry, cancellationToken) is not { } defaults)
            {
                continue;
            }

            if (string.IsNullOrEmpty(entry.WorkRoleId) && !string.IsNullOrEmpty(defaults.WorkRoleId))
            {
                entry.WorkRoleId = defaults.WorkRoleId;
            }

            if (string.IsNullOrEmpty(entry.StageId) && !string.IsNullOrEmpty(defaults.StageId))
            {
                entry.StageId = defaults.StageId;
            }
        }
    }

    /// <summary>
    /// Finds the first reason a validator gives not to keep an entry.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    public async Task<string> FindInvalidAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        foreach (var validator in _validators)
        {
            if (await validator.ValidateAsync(entry, cancellationToken) is { Length: > 0 } reason)
            {
                return reason;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds why a person's time in a span may not change, from the first lock that says.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="startUtc">The start of the span.</param>
    /// <param name="endUtc">The end of the span.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    public async Task<string> FindLockAsync(string userId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
    {
        foreach (var timeLock in _locks)
        {
            if (await timeLock.FindLockAsync(userId, startUtc, endUtc > startUtc ? endUtc : startUtc.AddSeconds(1), cancellationToken) is { Length: > 0 } reason)
            {
                return reason;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the clock that keeps a person's time.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The clock, or <see langword="null"/> when the person keeps their own time.</returns>
    public async Task<ExternalTimeClockInfo> FindClockAsync(string userId, CancellationToken cancellationToken = default)
    {
        foreach (var clock in _externalClocks)
        {
            if (await clock.FindAsync(userId, cancellationToken) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the name of the clock that keeps an entry.
    /// </summary>
    /// <param name="managedBy">The clock's id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The name; the id when no clock knows it.</returns>
    public async Task<string> NameClockAsync(string managedBy, CancellationToken cancellationToken = default)
    {
        foreach (var clock in _externalClocks)
        {
            if (await clock.FindByIdAsync(managedBy, cancellationToken) is { } found)
            {
                return found.Name ?? managedBy;
            }
        }

        return managedBy;
    }
}
