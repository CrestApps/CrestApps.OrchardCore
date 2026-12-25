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

/// <summary>
/// The approval steps editor of a ticket type or a category: its steps as the rows of a repeater.
/// </summary>
/// <param name="Prefix">The steps' field name.</param>
/// <param name="Steps">The steps.</param>
/// <param name="AccountAdministrators">Whether a step can go to the account's administrators.</param>
public sealed record TicketApprovalStepsEditor(string Prefix, List<TicketApprovalStepViewModel> Steps, bool AccountAdministrators);

/// <summary>
/// One approval step, as one row of the approval steps repeater.
/// </summary>
/// <param name="Prefix">The steps' field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The step.</param>
/// <param name="AccountAdministrators">Whether a step can go to the account's administrators.</param>
public sealed record TicketApprovalStepRowEditor(string Prefix, string Key, TicketApprovalStepViewModel Row, bool AccountAdministrators);
