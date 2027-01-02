using CrestApps.OrchardCore.OutboundRules.Core.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Keeps the answers of the databases of reassigned numbers.
/// </summary>
public interface IReassignedNumberStore
{
    /// <summary>
    /// Returns the latest answer that settles whether a number was given up after a day, or <see langword="null"/>.
    /// </summary>
    /// <param name="number">The number in E.164 form.</param>
    /// <param name="since">The day.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<ReassignedNumberRecord> FindAsync(string number, DateOnly since, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps an answer.
    /// </summary>
    /// <param name="record">The answer.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task SaveAsync(ReassignedNumberRecord record, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes every answer about a number, and returns how many there were.
    /// </summary>
    /// <param name="number">The number in E.164 form.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<int> DeleteAsync(string number, CancellationToken cancellationToken = default);
}
