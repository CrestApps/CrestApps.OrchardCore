using System.Text.Json.Nodes;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// A ticket ready to be opened again: its ticket type, category, routing, field values, checklist, child tickets, starting
/// status and estimate. Agents open a ticket from it ("New from template"), recurring schedules open one on each
/// occurrence, and a category's fulfilment opens its child tickets.
/// </summary>
public sealed class TicketTemplate : CatalogItem, ITicketSettingsRecord
{
    /// <summary>
    /// Gets or sets the template's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the template is for, shown to agents who choose it.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the ticket type, a content type with the ticket part. A template opens tickets of this type only.
    /// </summary>
    public string TicketType { get; set; }

    /// <summary>
    /// Gets or sets the category, a term of the ticket type's category taxonomy; empty for none.
    /// </summary>
    public string CategoryId { get; set; }

    /// <summary>
    /// Gets or sets the subject of a ticket opened from it.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the first message of a ticket opened from it.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets the desk; empty leaves it to the category, the ticket type and the request.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the team; empty leaves it to the category, the ticket type and the desk.
    /// </summary>
    public string TeamId { get; set; }

    /// <summary>
    /// Gets or sets the priority; empty leaves it to the category, the ticket type and the desk.
    /// </summary>
    public string PriorityId { get; set; }

    /// <summary>
    /// Gets or sets the status a ticket opened from it moves to once created (the default stage), such as "Scheduled";
    /// empty keeps the first new status.
    /// </summary>
    public string StatusId { get; set; }

    /// <summary>
    /// Gets or sets how long the work is expected to take, in minutes.
    /// </summary>
    public int? EstimatedMinutes { get; set; }

    /// <summary>
    /// Gets or sets the values of the ticket type's content fields, as the content item's JSON holds them, such as
    /// <c>{ "Ticket": { "Model": { "Text": "Dell 7440" } } }</c>. They are merged into a new ticket of the type.
    /// </summary>
    public JsonObject FieldValues { get; set; }

    /// <summary>
    /// Gets or sets the checklist of a ticket opened from it, one item per line, added to the ticket as an internal note.
    /// </summary>
    public List<string> ChecklistItems { get; set; } = [];

    /// <summary>
    /// Gets or sets the child tickets opened with each ticket, in order, each linked to it as its parent.
    /// </summary>
    public List<TicketTemplateChild> Children { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
