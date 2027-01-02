namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// Works out people's capacity and demand on each of their local dates (plan M12 F): capacity from their contract or
/// shifts minus holidays, time off and absences, gathered from every <see cref="ICapacityInputSource"/>; demand from
/// their allocations and, when asked, the scheduled work of every work item source. Computed on read, never stored.
/// </summary>
public interface ICapacityService
{
    /// <summary>
    /// Gets the capacity and demand of people over a range of dates.
    /// </summary>
    /// <param name="staffMemberIds">The staff members.</param>
    /// <param name="from">The first date.</param>
    /// <param name="to">The last date.</param>
    /// <param name="options">What to count as demand, or <see langword="null"/> for every allocation.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Each person found, in the order asked.</returns>
    Task<IReadOnlyList<PersonCapacity>> GetCapacityAsync(IReadOnlyCollection<string> staffMemberIds, DateOnly from, DateOnly to, CapacityOptions options = null, CancellationToken cancellationToken = default);
}
