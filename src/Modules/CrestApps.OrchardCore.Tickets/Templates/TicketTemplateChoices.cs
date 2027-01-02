using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Builds the choices of the page an agent opens a ticket from a template on.
/// </summary>
internal static class TicketTemplateChoices
{
    /// <summary>
    /// Gets the templates of the ticket types some desks take.
    /// </summary>
    /// <param name="templates">The template service.</param>
    /// <param name="desks">The desks.</param>
    /// <param name="typeNames">The names of the ticket types, by technical name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The choices.</returns>
    public static async Task<List<TicketTemplateChoice>> GetChoicesAsync(this ITicketTemplateService templates, IReadOnlyCollection<TicketDesk> desks, Dictionary<string, string> typeNames, CancellationToken cancellationToken)
        => [.. (await templates.ListAsync(cancellationToken: cancellationToken))
            .Where(template => desks.Any(desk => TicketCreateDesks.Takes(desk, template.TicketType)))
            .Select(template => new TicketTemplateChoice(
                template.ItemId,
                template.Name,
                template.Description,
                typeNames.GetValueOrDefault(template.TicketType ?? string.Empty) ?? template.TicketType,
                template.TicketType))];
}
