namespace CrestApps.OrchardCore.Tickets.ViewModels;

/// <summary>
/// One approval step of a ticket type.
/// </summary>
public class TicketApprovalStepViewModel
{
    /// <summary>
    /// Gets or sets the step's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the users who may decide it.
    /// </summary>
    public List<string> ApproverIds { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the requester's manager may decide it.
    /// </summary>
    public bool RequesterManager { get; set; }

    /// <summary>
    /// Gets or sets whether the administrators of the ticket's account may decide it.
    /// </summary>
    public bool AccountAdministrators { get; set; }
}
