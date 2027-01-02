using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Which allocations a list shows.
/// </summary>
public sealed class AllocationListQuery
{
    /// <summary>Gets or sets the status, or <see langword="null"/> for both.</summary>
    public AllocationStatus? Status { get; set; }

    /// <summary>Gets or sets the kind, or <see langword="null"/> for both.</summary>
    public AllocationKind? Kind { get; set; }

    /// <summary>Gets or sets the people, or none for all in scope.</summary>
    public IReadOnlyCollection<string> StaffMemberIds { get; set; } = [];

    /// <summary>Gets or sets the work role, or <see langword="null"/>.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets whether only allocations in conflict are listed.</summary>
    public bool ConflictsOnly { get; set; }

    /// <summary>Gets or sets the first date allocations must reach, or <see langword="null"/>.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Gets or sets the last date allocations must start by, or <see langword="null"/>.</summary>
    public DateOnly? To { get; set; }

    /// <summary>Gets or sets how many to skip.</summary>
    public int Skip { get; set; }

    /// <summary>Gets or sets how many to take, at most 200.</summary>
    public int Take { get; set; } = 50;
}
