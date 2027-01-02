namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// A step of the escalation chain editor, as one row of its repeater.
/// </summary>
/// <param name="Prefix">The steps' field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The step.</param>
/// <param name="Editor">The chain editor, for its targets and roles.</param>
public sealed record TicketEscalationStepRowEditor(string Prefix, string Key, TicketEscalationStepViewModel Row, TicketEscalationChainViewModel Editor);
