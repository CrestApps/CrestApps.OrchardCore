using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Approvals.ViewModels;

/// <summary>
/// The editor of an approval delegation.
/// </summary>
public class ApprovalDelegationViewModel
{
    /// <summary>
    /// Gets or sets whose approvals are handed over.
    /// </summary>
    public string DelegatorUserId { get; set; }

    /// <summary>
    /// Gets or sets who decides in their place.
    /// </summary>
    public string DelegateUserId { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly? StartsOn { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly? EndsOn { get; set; }

    /// <summary>
    /// Gets or sets the approval types handed over; empty for every type.
    /// </summary>
    public string[] Types { get; set; } = [];

    /// <summary>
    /// Gets or sets the note.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the approval types to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TypeOptions { get; set; } = [];
}
