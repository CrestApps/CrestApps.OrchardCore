namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// A child ticket a template opens with its ticket, such as "Order the laptop" under "New starter".
/// </summary>
public sealed class TicketTemplateChild
{
    /// <summary>
    /// Gets or sets the child's subject.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the child's first message.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets the child's ticket type; empty uses the parent's.
    /// </summary>
    public string TicketType { get; set; }

    /// <summary>
    /// Gets or sets the child's team; empty uses the parent's.
    /// </summary>
    public string TeamId { get; set; }

    /// <summary>
    /// Gets or sets the child's assignee, a staff user; empty leaves it to assignment.
    /// </summary>
    public string AssigneeId { get; set; }

    /// <summary>
    /// Gets or sets the child's priority; empty uses the parent's.
    /// </summary>
    public string PriorityId { get; set; }

    /// <summary>
    /// Gets or sets how long the child's work is expected to take, in minutes.
    /// </summary>
    public int? EstimatedMinutes { get; set; }
}
