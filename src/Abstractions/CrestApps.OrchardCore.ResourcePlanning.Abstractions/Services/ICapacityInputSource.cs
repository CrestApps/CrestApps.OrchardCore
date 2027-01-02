namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// Adds to people's capacity inputs what one building block knows: Workforce gives published shifts and approved time
/// off, Business Hours the holidays, Calendars the absences. Register one with
/// <c>services.AddCapacityInputSource&lt;T&gt;()</c>; they run in <see cref="Order"/>, after the contract or shift
/// pattern of each person's profile is set.
/// </summary>
public interface ICapacityInputSource
{
    /// <summary>
    /// Gets the order the source runs in: sources of working time first (below 100), then what takes it away.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Adds to the inputs of the people of a request.
    /// </summary>
    /// <param name="context">The people, their inputs and the range.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ContributeAsync(CapacityInputContext context, CancellationToken cancellationToken = default);
}
