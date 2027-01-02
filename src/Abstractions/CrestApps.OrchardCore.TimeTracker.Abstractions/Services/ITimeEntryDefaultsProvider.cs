using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Supplies what a new time entry gets when it doesn't say, such as the stage a ticket's desk records work in, or the
/// work role the person bills as. The time tracker asks every provider, lowest <see cref="Order"/> first, while it
/// creates an entry, and each value is taken from the first provider that has one: the module the time is logged on
/// (a ticket, a project task) comes before the person's own default. Register one with
/// <c>services.AddTimeEntryDefaultsProvider&lt;T&gt;()</c>.
/// </summary>
public interface ITimeEntryDefaultsProvider
{
    /// <summary>
    /// Gets the order the provider is asked in; lower first. Providers of the record the time is logged on use
    /// <see cref="TimeEntryDefaultsOrder.Subject"/>, providers of the person <see cref="TimeEntryDefaultsOrder.Person"/>.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Finds the defaults of an entry being created.
    /// </summary>
    /// <param name="entry">The entry, with its person, source and source ref.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The defaults this provider knows, or <see langword="null"/>.</returns>
    Task<TimeEntryDefaults> GetDefaultsAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}
