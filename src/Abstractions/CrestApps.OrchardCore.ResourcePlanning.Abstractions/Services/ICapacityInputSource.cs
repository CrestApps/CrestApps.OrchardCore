using CrestApps.OrchardCore.ResourcePlanning.Models;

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

/// <summary>
/// The people whose capacity is worked out, and the range.
/// </summary>
public sealed class CapacityInputContext
{
    /// <summary>
    /// Gets or sets the first date, in each person's own dates.
    /// </summary>
    public DateOnly From { get; set; }

    /// <summary>
    /// Gets or sets the last date.
    /// </summary>
    public DateOnly To { get; set; }

    /// <summary>
    /// Gets or sets an instant before the first date starts in any time zone.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets an instant after the last date ends in any time zone.
    /// </summary>
    public DateTime ToUtc { get; set; }

    /// <summary>
    /// Gets or sets the people.
    /// </summary>
    public IReadOnlyList<CapacityPerson> People { get; set; } = [];
}

/// <summary>
/// A person whose capacity is worked out, and the input sources add to.
/// </summary>
public sealed class CapacityPerson
{
    /// <summary>
    /// Gets or sets the staff member.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets their user, or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets where their working time comes from.
    /// </summary>
    public CapacitySourceKind Source { get; set; }

    /// <summary>
    /// Gets or sets the Business Hours schedule whose closed dates are their holidays, or <see langword="null"/>.
    /// </summary>
    public string HolidayScheduleId { get; set; }

    /// <summary>
    /// Gets or sets their input.
    /// </summary>
    public CapacityInput Input { get; set; } = new();
}
