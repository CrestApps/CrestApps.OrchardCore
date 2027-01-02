using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;

/// <summary>
/// The Time Approvals list: a search in the person's name and a status filter.
/// </summary>
public class TimeApprovalsIndexViewModel
{
    /// <summary>
    /// Gets or sets the search text, a person's name.
    /// </summary>
    public string Q { get; set; }

    /// <summary>
    /// Gets or sets the status filter, the name of a <see cref="TimeApprovalStatus"/>.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the rows.
    /// </summary>
    [BindNever]
    public AdminListContext<TimeApproval> List { get; set; }
}
