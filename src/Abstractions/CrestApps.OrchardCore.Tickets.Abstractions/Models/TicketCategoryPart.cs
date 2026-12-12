using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// What a ticket category gives the tickets filed under it, on a taxonomy term (the <c>TicketCategory</c> term type). Every
/// value is optional: a sub-category takes what it leaves empty from the nearest category above it that sets it.
/// </summary>
public sealed class TicketCategoryPart : ContentPart
{
    /// <summary>
    /// Gets or sets the desk a new ticket of the category goes to.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the team a new ticket of the category goes to.
    /// </summary>
    public string TeamId { get; set; }

    /// <summary>
    /// Gets or sets the priority a new ticket of the category starts with.
    /// </summary>
    public string PriorityId { get; set; }

    /// <summary>
    /// Gets or sets the service-level policy of the category's tickets, after the account's.
    /// </summary>
    public string ServiceLevelPolicyId { get; set; }

    /// <summary>
    /// Gets or sets whether customers can't choose the category (or those under it) in the portal and the web form.
    /// </summary>
    public bool HiddenFromCustomers { get; set; }

    /// <summary>
    /// Gets or sets what customers read about the category when they choose it.
    /// </summary>
    public string CustomerDescription { get; set; }

    /// <summary>
    /// Gets or sets the approval steps a new ticket of the category waits for before work goes on (with Ticket Approvals
    /// on), instead of its ticket type's; none takes them from the category above, then the type.
    /// </summary>
    public List<TicketApprovalStepDefinition> ApprovalSteps { get; set; } = [];

    /// <summary>
    /// Gets or sets the status a ticket of the category waits for its approval in; empty for the first waiting status.
    /// </summary>
    public string ApprovalWaitingStatusId { get; set; }

    /// <summary>
    /// Gets or sets the ticket template whose child tickets open under a request of the category once it may go ahead
    /// (approved, or needing no approval), with Ticket Templates on.
    /// </summary>
    public string FulfilmentTemplateId { get; set; }

    /// <summary>
    /// Gets or sets the accounts the category is offered to in the portal and the web form; empty offers it to every
    /// account. Enforced when a customer submits a request.
    /// </summary>
    public List<string> AccountIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the price customers read with the category, such as "$120 per laptop"; nothing is charged.
    /// </summary>
    public string DisplayedPrice { get; set; }
}
