namespace CrestApps.OrchardCore.Tickets.ViewModels;

/// <summary>
/// The approval steps editor of a ticket type or a category: its steps as the rows of a repeater.
/// </summary>
/// <param name="Prefix">The steps' field name.</param>
/// <param name="Steps">The steps.</param>
/// <param name="AccountAdministrators">Whether a step can go to the account's administrators.</param>
public sealed record TicketApprovalStepsEditor(string Prefix, List<TicketApprovalStepViewModel> Steps, bool AccountAdministrators);
