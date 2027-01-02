using System.Security.Claims;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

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
