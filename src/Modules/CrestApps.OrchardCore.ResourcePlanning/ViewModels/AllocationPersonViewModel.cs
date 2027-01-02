using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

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
