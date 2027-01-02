using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The Knowledge panel of a ticket.
/// </summary>
public class TicketKnowledgeArticlesViewModel
{
    [BindNever]
    public string TicketId { get; set; }

    [BindNever]
    public bool CanCreate { get; set; }

    [BindNever]
    public List<(string Id, string Title)> Articles { get; set; } = [];
}
