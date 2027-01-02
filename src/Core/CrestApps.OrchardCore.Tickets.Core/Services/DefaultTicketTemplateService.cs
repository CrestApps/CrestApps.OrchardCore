using System.Text;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Opens tickets from ticket templates through the ticket service, so a template's ticket follows every rule a ticket
/// typed by an agent does (desks, categories, service levels, observers).
/// </summary>
public sealed class DefaultTicketTemplateService : ITicketTemplateService
{
    private readonly ICatalog<TicketTemplate> _templates;
    private readonly ITicketService _tickets;
    private readonly IContentManager _contentManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultTicketTemplateService"/> class.
    /// </summary>
    /// <param name="templates">The templates.</param>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DefaultTicketTemplateService(
        ICatalog<TicketTemplate> templates,
        ITicketService tickets,
        IContentManager contentManager,
        IStringLocalizer<DefaultTicketTemplateService> stringLocalizer)
    {
        _templates = templates;
        _tickets = tickets;
        _contentManager = contentManager;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<TicketTemplate> FindAsync(string templateId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(templateId) ? null : await _templates.FindByIdAsync(templateId, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TicketTemplate>> ListAsync(string ticketType = null, CancellationToken cancellationToken = default)
        => [.. (await _templates.GetAllAsync(cancellationToken))
            .Where(template => string.IsNullOrEmpty(ticketType) || string.Equals(template.TicketType, ticketType, StringComparison.OrdinalIgnoreCase))
            .OrderBy(template => template.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <inheritdoc/>
    public bool ApplyFields(TicketTemplate template, ContentItem ticket)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(ticket);

        if (!IsOfType(template, ticket.ContentType))
        {
            return false;
        }

        if (template.FieldValues is { Count: > 0 } values)
        {
            // The template's values go under the item's own parts, field by field; the ticket part is the service's.
            var data = (JsonObject)values.DeepClone();
            data.Remove(TicketsConstants.PartName);
            ticket.Merge(data);
        }

        if (!string.IsNullOrWhiteSpace(template.Subject))
        {
            ticket.DisplayText = template.Subject.Trim();
        }

        return true;
    }

    /// <inheritdoc/>
    public async Task<TicketTemplateResult> ApplyAsync(TicketTemplate template, TicketCreateRequest request, TicketActor actor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(request);

        var asked = request.Ticket?.ContentType ?? request.ContentType;

        if (string.IsNullOrWhiteSpace(template.TicketType))
        {
            return Refuse(S["The {0} template names no ticket type.", template.Name]);
        }

        if (!string.IsNullOrWhiteSpace(asked) && !IsOfType(template, asked))
        {
            return Refuse(S["The {0} template opens {1} tickets, not {2} tickets.", template.Name, template.TicketType, asked]);
        }

        request.ContentType = template.TicketType;

        // An item an editor filled already shows the template's values as the agent left them.
        if (request.Ticket is null)
        {
            request.Ticket = await _contentManager.NewAsync(template.TicketType);
            ApplyFields(template, request.Ticket);
        }

        request.Subject = FirstNonEmpty(request.Subject, request.Ticket.DisplayText, template.Subject);
        request.Body = FirstNonEmpty(request.Body, template.Body);
        request.CategoryId = FirstNonEmpty(request.CategoryId, template.CategoryId);
        request.DeskId = FirstNonEmpty(request.DeskId, template.DeskId);
        request.TeamId = FirstNonEmpty(request.TeamId, template.TeamId);
        request.PriorityId = FirstNonEmpty(request.PriorityId, template.PriorityId);
        request.EstimatedMinutes ??= template.EstimatedMinutes;

        var created = await _tickets.CreateAsync(request, cancellationToken);

        if (!created.Succeeded)
        {
            return new TicketTemplateResult { Errors = created.Errors };
        }

        actor ??= request.CreatedBy.IsEmpty ? TicketActor.Site : new TicketActor { Party = request.CreatedBy };

        var ticketId = created.Ticket.ContentItemId;
        var warnings = new List<string>();

        if (!string.IsNullOrEmpty(template.StatusId))
        {
            var moved = await _tickets.UpdateAsync(ticketId, new TicketUpdate
            {
                StatusId = template.StatusId,
                Reason = S["Opened from the {0} template.", template.Name],
            }, actor, cancellationToken);

            warnings.AddRange(moved.Errors);
        }

        if (Checklist(template) is { } checklist)
        {
            var noted = await _tickets.ReplyAsync(ticketId, new TicketReply
            {
                IsInternal = true,
                Body = checklist,
                Author = actor.Party,
                AuthorName = actor.Name,
                Actor = actor,
            }, cancellationToken);

            warnings.AddRange(noted.Errors);
        }

        var ticket = await _tickets.GetAsync(ticketId) ?? created.Ticket;
        var children = await CreateChildrenAsync(template, ticket, actor, cancellationToken);

        return new TicketTemplateResult
        {
            Ticket = ticket,
            Children = children.Children,
            Warnings = [.. warnings, .. children.Warnings],
        };
    }

    /// <inheritdoc/>
    public async Task<TicketTemplateResult> CreateChildrenAsync(TicketTemplate template, ContentItem parent, TicketActor actor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(parent);

        actor ??= TicketActor.Site;

        var part = parent.GetOrCreate<TicketPart>();
        var children = new List<ContentItem>();
        var warnings = new List<string>();

        foreach (var child in template.Children ?? [])
        {
            if (string.IsNullOrWhiteSpace(child?.Subject))
            {
                continue;
            }

            var result = await _tickets.CreateAsync(new TicketCreateRequest
            {
                ContentType = FirstNonEmpty(child.TicketType, parent.ContentType),
                Subject = child.Subject.Trim(),
                Body = child.Body,
                DeskId = part.DeskId,
                TeamId = FirstNonEmpty(child.TeamId, part.TeamId),
                AssigneeId = child.AssigneeId,
                PriorityId = FirstNonEmpty(child.PriorityId, part.PriorityId),
                EstimatedMinutes = child.EstimatedMinutes,
                Requester = part.Requester,
                RequesterContact = part.RequesterContact,
                AccountId = part.AccountId,
                Channel = part.Channel,
                CreatedBy = actor.Party,
            }, cancellationToken);

            if (!result.Succeeded)
            {
                warnings.Add(S["The child ticket {0} wasn't opened: {1}", child.Subject, string.Join(" ", result.Errors)]);

                continue;
            }

            var linked = await _tickets.LinkAsync(result.Ticket.ContentItemId, new RecordRef(TicketsConstants.RecordKind, parent.ContentItemId), TicketLinkKinds.Parent, actor, cancellationToken);

            warnings.AddRange(linked.Errors);
            children.Add(result.Ticket);
        }

        return new TicketTemplateResult { Ticket = parent, Children = children, Warnings = warnings };
    }

    /// <summary>
    /// Writes a template's checklist as the text of an internal note: one open task per item.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <returns>The note, or <see langword="null"/> when the template has no checklist.</returns>
    public string Checklist(TicketTemplate template)
    {
        var items = (template?.ChecklistItems ?? []).Where(item => !string.IsNullOrWhiteSpace(item)).Select(item => item.Trim()).ToList();

        if (items.Count == 0)
        {
            return null;
        }

        var text = new StringBuilder(S["Checklist"]).AppendLine(":");

        foreach (var item in items)
        {
            text.Append("- [ ] ").AppendLine(item);
        }

        return text.ToString().TrimEnd();
    }

    private static bool IsOfType(TicketTemplate template, string contentType)
        => string.Equals(template.TicketType, contentType, StringComparison.OrdinalIgnoreCase);

    private static TicketTemplateResult Refuse(string error)
        => new() { Errors = [error] };

    private static string FirstNonEmpty(params string[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
}
