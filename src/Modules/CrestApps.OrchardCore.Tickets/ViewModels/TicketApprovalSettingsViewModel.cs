namespace CrestApps.OrchardCore.Tickets.ViewModels;

/// <summary>
/// The approval steps of a ticket type.
/// </summary>
public class TicketApprovalSettingsViewModel
{
    /// <summary>
    /// How many steps an approval has at most.
    /// </summary>
    public const int MaxSteps = 3;

    /// <summary>
    /// Gets or sets the steps, in order.
    /// </summary>
    public List<TicketApprovalStepViewModel> Steps { get; set; } = [];

    /// <summary>
    /// Gets or sets the status a ticket waits in.
    /// </summary>
    public string WaitingStatusId { get; set; }

    /// <summary>
    /// Gets or sets the statuses to choose from.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Statuses { get; set; } = [];
}
