using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI.Access;

/// <summary>
/// The tickets of a list of replies that the caller may write these replies on. The tool leaves out the others.
/// </summary>
/// <param name="Tickets">The tickets, by the id or number the call gives.</param>
internal sealed record TicketReplyTargets(IReadOnlyDictionary<string, ContentItem> Tickets);
