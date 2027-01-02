namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// A child ticket row of the template editor.
/// </summary>
public class TicketTemplateChildViewModel
{
    public string Subject { get; set; }

    public string Body { get; set; }

    public string TeamId { get; set; }

    public string PriorityId { get; set; }

    public int? EstimatedMinutes { get; set; }

    public string TicketType { get; set; }

    public string AssigneeId { get; set; }
}
