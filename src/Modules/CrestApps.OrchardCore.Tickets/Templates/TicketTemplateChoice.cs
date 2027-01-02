namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// A template an agent may open a ticket from.
/// </summary>
/// <param name="Id">The template's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">What it is for.</param>
/// <param name="TypeName">The name of its ticket type.</param>
/// <param name="ContentType">Its ticket type.</param>
public sealed record TicketTemplateChoice(string Id, string Name, string Description, string TypeName, string ContentType);
