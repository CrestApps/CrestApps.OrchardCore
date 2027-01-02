namespace CrestApps.OrchardCore.Tickets.Core.AI;

/// <summary>
/// A label a triage may choose: a category, a priority or a desk.
/// </summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its name.</param>
public sealed record TicketAIOption(string Id, string Name);
