namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// A child ticket of the template editor, as one row of its repeater.
/// </summary>
/// <param name="Prefix">The list's field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The child ticket.</param>
/// <param name="Editor">The template editor, for its ticket types and priorities.</param>
public sealed record TicketTemplateChildRowEditor(string Prefix, string Key, TicketTemplateChildViewModel Row, TicketTemplateViewModel Editor);
