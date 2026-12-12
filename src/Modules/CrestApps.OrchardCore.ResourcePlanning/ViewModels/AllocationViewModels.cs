using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// The allocations list and its filters.
/// </summary>
public class AllocationListViewModel
{
    /// <summary>Gets or sets the status shown, or <see langword="null"/> for both.</summary>
    public AllocationStatus? Status { get; set; } = AllocationStatus.Active;

    /// <summary>Gets or sets the kind shown, or <see langword="null"/> for both.</summary>
    public AllocationKind? Kind { get; set; }

    /// <summary>Gets or sets whether only allocations in conflict are shown.</summary>
    public bool Conflicts { get; set; }

    /// <summary>Gets or sets the person shown, or <see langword="null"/> for everybody in scope.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets whether the user may book allocations.</summary>
    [BindNever]
    public bool CanCreate { get; set; }

    /// <summary>Gets or sets the list.</summary>
    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// The work an allocation is for.
/// </summary>
public class AllocationWorkViewModel
{
    /// <summary>Gets or sets the work, as Kind:Id, or empty for time held without work.</summary>
    public string WorkItem { get; set; }

    /// <summary>Gets or sets a note.</summary>
    public string Notes { get; set; }

    /// <summary>Gets or sets the work the user may choose.</summary>
    [BindNever]
    public List<SelectListItem> WorkItems { get; set; } = [];
}

/// <summary>
/// The person or work role an allocation books.
/// </summary>
public class AllocationPersonViewModel
{
    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets whether the work is given to the person too.</summary>
    public bool AssignWorkItem { get; set; }

    /// <summary>Gets or sets the work roles to choose from; empty when Rates is off.</summary>
    [BindNever]
    public List<SelectListItem> WorkRoles { get; set; } = [];
}

/// <summary>
/// The hours an allocation books.
/// </summary>
public class AllocationHoursViewModel
{
    /// <summary>Gets or sets the first date.</summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>Gets or sets the last date.</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>Gets or sets whether hours are booked for each working day (else in all).</summary>
    public bool ByDay { get; set; } = true;

    /// <summary>Gets or sets the hours of each working day.</summary>
    public decimal? HoursPerDay { get; set; }

    /// <summary>Gets or sets the hours in all.</summary>
    public decimal? TotalHours { get; set; }

    /// <summary>Gets or sets how firmly the hours are booked.</summary>
    public AllocationKind Kind { get; set; }

    /// <summary>Gets or sets why confirmed hours may take the person over capacity.</summary>
    public string OverrideReason { get; set; }

    /// <summary>Gets or sets whether the user may book over capacity.</summary>
    [BindNever]
    public bool CanOverride { get; set; }
}

/// <summary>
/// An allocation in the list, with what its row shows.
/// </summary>
/// <param name="Allocation">The allocation.</param>
/// <param name="PersonName">The person's name, or <see langword="null"/> for a work role.</param>
/// <param name="RoleName">The work role's name, or <see langword="null"/>.</param>
/// <param name="WorkItem">The work as the viewer may see it, or <see langword="null"/>.</param>
public sealed record AllocationRowViewModel(Allocation Allocation, string PersonName, string RoleName, WorkItemSummary WorkItem);
