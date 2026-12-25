using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Opens tickets from ticket templates (<see cref="TicketTemplate"/>): agents' "New from template", recurring schedules
/// and a category's fulfilment all go through it, so a template always gives the same ticket.
/// </summary>
public interface ITicketTemplateService
{
    /// <summary>
    /// Finds a template.
    /// </summary>
    /// <param name="templateId">The template's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The template, or <see langword="null"/>.</returns>
    Task<TicketTemplate> FindAsync(string templateId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the templates, by name.
    /// </summary>
    /// <param name="ticketType">A ticket type to keep only its templates; <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The templates.</returns>
    Task<IReadOnlyList<TicketTemplate>> ListAsync(string ticketType = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts a template's subject and field values on a new, unsaved ticket of its type, as an editor shows them before
    /// the agent changes them.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="ticket">The new ticket.</param>
    /// <returns><see langword="false"/> when the ticket is of another type, which is left as it is.</returns>
    bool ApplyFields(TicketTemplate template, ContentItem ticket);

    /// <summary>
    /// Opens a ticket from a template: what the request says wins, the template fills in the rest (subject, message,
    /// category, desk, team, priority, estimate and, when the request brings no item an editor filled, the field values).
    /// Once the ticket exists, it moves to the template's status, gets the checklist as an internal note and its child
    /// tickets, each linked to it as its parent.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="request">The request: requester, account, channel and anything that overrides the template.</param>
    /// <param name="actor">Who opens it, for the timeline; <see langword="null"/> for the site.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ticket and its children, or why it was refused, such as a request for another ticket type.</returns>
    Task<TicketTemplateResult> ApplyAsync(TicketTemplate template, TicketCreateRequest request, TicketActor actor = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a template's child tickets under an existing ticket, each linked to it as its parent, on its desk, for its
    /// requester and account.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="parent">The parent ticket.</param>
    /// <param name="actor">Who opens them, for the timeline; <see langword="null"/> for the site.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The children opened and what went wrong with the others.</returns>
    Task<TicketTemplateResult> CreateChildrenAsync(TicketTemplate template, ContentItem parent, TicketActor actor = null, CancellationToken cancellationToken = default);
}
