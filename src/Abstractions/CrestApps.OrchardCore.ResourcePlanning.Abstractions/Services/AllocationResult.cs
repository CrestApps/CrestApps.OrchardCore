using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// What became of an allocation command.
/// </summary>
public sealed class AllocationResult
{
    /// <summary>Gets the allocation as saved.</summary>
    public Allocation Allocation { get; init; }

    /// <summary>Gets why it was refused; empty when it succeeded.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Gets the dates the person is over capacity on with the booking.</summary>
    public IReadOnlyList<DateOnly> OverallocatedDates { get; init; } = [];

    /// <summary>Gets whether it was refused only for want of an override (the permission or a reason).</summary>
    public bool RequiresOverride { get; init; }

    /// <summary>Gets what went wrong giving the work to the person, after the booking was saved.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Gets whether it succeeded.</summary>
    public bool Succeeded => Errors.Count == 0 && Allocation is not null;
}
