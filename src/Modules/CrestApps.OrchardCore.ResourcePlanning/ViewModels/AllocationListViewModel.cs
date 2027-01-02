using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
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
