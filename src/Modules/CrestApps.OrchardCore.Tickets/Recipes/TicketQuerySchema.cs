using CrestApps.OrchardCore.Tickets.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Describes <see cref="TicketQuery"/>, which ticket views and boards keep, to CrestApps Recipes.
/// </summary>
internal static class TicketQuerySchema
{
    /// <summary>
    /// Builds the schema of the query.
    /// </summary>
    /// <param name="description">What the query chooses.</param>
    public static JsonSchemaBuilder Build(string description)
        => Record(
            description,
            (nameof(TicketQuery.Search), Text("The text to find: a ticket number, or words that are all in the subject.")),
            (nameof(TicketQuery.DeskIds), TextList("The desks to list.")),
            (nameof(TicketQuery.Categories), ListOf(Choice<TicketStatusCategory>("A status category."), "The status categories to list.")),
            (nameof(TicketQuery.StatusIds), TextList("The statuses to list.")),
            (nameof(TicketQuery.PriorityIds), TextList("The priorities to list.")),
            (nameof(TicketQuery.TeamIds), TextList("The teams to list.")),
            (nameof(TicketQuery.Assignee), Text("Whose tickets to list: a user id, Me or Unassigned; empty lists everybody's.")),
            (nameof(TicketQuery.ContentTypes), TextList("The ticket types to list.")),
            (nameof(TicketQuery.Requester), Text("The requester to list, as Kind:Id or as their e-mail address.")),
            (nameof(TicketQuery.AccountId), Text("The account to list.")),
            (nameof(TicketQuery.CategoryId), Text("A category: the tickets filed under it or a category below it.")),
            (nameof(TicketQuery.DueWithin), Text("A span: only tickets with a service-level timer due within it, or overdue, are listed.")),
            (nameof(TicketQuery.SolvedBeforeUtc), UtcDateTime("A time: only tickets solved before it are listed.", optional: true)),
            (nameof(TicketQuery.Sort), Choice<TicketSort>("The order.")),
            (nameof(TicketQuery.Skip), WholeNumber("How many to skip.")),
            (nameof(TicketQuery.Take), WholeNumber("How many to take.")));
}
