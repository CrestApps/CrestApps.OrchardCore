using System.Security.Claims;
using CrestApps.OrchardCore.ResourcePlanning.Models;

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

/// <summary>
/// What a capacity request counts as demand.
/// </summary>
public sealed class CapacityOptions
{
    /// <summary>
    /// Gets or sets the kinds of allocation that count, or <see langword="null"/> for both.
    /// </summary>
    public IReadOnlyCollection<AllocationKind> DemandKinds { get; set; }

    /// <summary>
    /// Gets or sets whether the scheduled work of the work item sources counts too, for work no allocation covers.
    /// </summary>
    public bool IncludeWorkItems { get; set; }

    /// <summary>
    /// Gets or sets who looks, for the work items they may see; <see langword="null"/> sees them all masked.
    /// </summary>
    public ClaimsPrincipal Viewer { get; set; }

    /// <summary>
    /// Gets or sets the allocations left out, such as one being moved.
    /// </summary>
    public IReadOnlyCollection<string> ExcludedAllocationIds { get; set; } = [];

    /// <summary>
    /// Gets or sets demand added for some people, such as an allocation being booked, by staff member.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<CapacityDemand>> ExtraDemands { get; set; }
}

/// <summary>
/// A person's capacity and demand over a range of their dates.
/// </summary>
public sealed class PersonCapacity
{
    /// <summary>
    /// Gets or sets the staff member.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the person's user, or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's name.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the person's time zone.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the person's utilization target, in percent.
    /// </summary>
    public int UtilizationTargetPercent { get; set; }

    /// <summary>
    /// Gets or sets the dates, or why the person's input was refused.
    /// </summary>
    public CapacityResult Result { get; set; }

    /// <summary>
    /// Gets or sets the demand counted: allocations and the scheduled work no allocation covers.
    /// </summary>
    public IReadOnlyList<CapacityDemand> Demands { get; set; } = [];

    /// <summary>
    /// Gets or sets the scheduled work assigned to the person in the range, masked where the viewer may not see it.
    /// </summary>
    public IReadOnlyList<WorkItemSummary> WorkItems { get; set; } = [];
}
