namespace CrestApps.OrchardCore.Tickets.ViewModels;

/// <summary>
/// One approval step, as one row of the approval steps repeater.
/// </summary>
/// <param name="Prefix">The steps' field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The step.</param>
/// <param name="AccountAdministrators">Whether a step can go to the account's administrators.</param>
public sealed record TicketApprovalStepRowEditor(string Prefix, string Key, TicketApprovalStepViewModel Row, bool AccountAdministrators);
