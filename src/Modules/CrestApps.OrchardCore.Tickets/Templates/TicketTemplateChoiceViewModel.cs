namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The templates an agent may open a ticket from.
/// </summary>
public class TicketTemplateChoiceViewModel
{
    public IReadOnlyList<TicketTemplateChoice> Templates { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may add ticket templates, so the page offers to when there are none.
    /// </summary>
    public bool CanManage { get; set; }
}
