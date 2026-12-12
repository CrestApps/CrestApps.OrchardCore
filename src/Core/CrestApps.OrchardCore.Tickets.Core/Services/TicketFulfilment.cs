using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Fulfils a request of a service catalog category (<see cref="TicketCategory.FulfilmentTemplateId"/>): once the request
/// may go ahead (approved, or needing no approval), the template's child tickets open under it, once.
/// </summary>
public sealed class TicketFulfilment
{
    /// <summary>
    /// The key a fulfilled request keeps (<see cref="TicketPart.RunKeys"/>), so its children open once.
    /// </summary>
    public const string RunKey = "fulfilment";

    private readonly ITicketService _tickets;
    private readonly ITicketTemplateService _templates;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketFulfilment"/> class.
    /// </summary>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="templates">The ticket templates.</param>
    /// <param name="services">The services, for the categories when categories are on.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketFulfilment(ITicketService tickets, ITicketTemplateService templates, IServiceProvider services, IStringLocalizer<TicketFulfilment> stringLocalizer)
    {
        _tickets = tickets;
        _templates = templates;
        _services = services;
        S = stringLocalizer;
    }

    /// <summary>
    /// Opens the fulfilment's child tickets of a request when it may go ahead and wasn't fulfilled yet.
    /// </summary>
    /// <param name="ticketId">The request.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was opened, or <see langword="null"/> when nothing was due.</returns>
    public async Task<TicketTemplateResult> FulfilWhenReadyAsync(string ticketId, CancellationToken cancellationToken = default)
    {
        if (await _tickets.GetAsync(ticketId) is not { } ticket || !ticket.TryGet<TicketPart>(out var part) || string.IsNullOrEmpty(part.CategoryId))
        {
            return null;
        }

        // A request waiting for approval is fulfilled when approved; a refused one never.
        if (part.Approval?.State is TicketApprovalState.Pending or TicketApprovalState.Rejected
            || part.RunKeys?.Contains(RunKey, StringComparer.Ordinal) == true
            || _services.GetService<ITicketCategoryService>() is not { } categories
            || await categories.FindAsync(ticket.ContentType, part.CategoryId, cancellationToken) is not { FulfilmentTemplateId.Length: > 0 } category
            || await _templates.FindAsync(category.FulfilmentTemplateId, cancellationToken) is not { } template
            || !await _tickets.TryMarkOnceAsync(ticketId, RunKey, cancellationToken))
        {
            return null;
        }

        var result = await _templates.CreateChildrenAsync(template, ticket, TicketActor.Site, cancellationToken);
        var opened = string.Join(", ", result.Children.Select(child => child.GetOrCreate<TicketPart>().Number));
        var body = result.Children.Count == 0
            ? S["Fulfilment: the {0} template opened no child ticket.", template.Name].Value
            : S["Fulfilment: opened {0} from the {1} template.", opened, template.Name].Value;

        if (result.Warnings.Count > 0)
        {
            body += "\n\n" + string.Join("\n", result.Warnings);
        }

        await _tickets.ReplyAsync(ticketId, new TicketReply { IsInternal = true, Body = body, Actor = TicketActor.Site }, cancellationToken);

        return result;
    }
}

/// <summary>
/// Fulfils requests of service catalog categories: a new request once its work is committed (so an approval another
/// observer started is seen), and an approved one when its approval is decided.
/// </summary>
public sealed class TicketFulfilmentObserver : ITicketObserver
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketFulfilmentObserver"/> class.
    /// </summary>
    /// <param name="services">The services; the fulfilment is resolved when used, as it uses the ticket service that runs
    /// the observers.</param>
    public TicketFulfilmentObserver(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public Task CreatedAsync(ContentItem ticket, CancellationToken cancellationToken = default)
    {
        var ticketId = ticket.ContentItemId;

        if (ShellScope.Current is not null)
        {
            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<TicketFulfilment>().FulfilWhenReadyAsync(ticketId));

            return Task.CompletedTask;
        }

        return _services.GetRequiredService<TicketFulfilment>().FulfilWhenReadyAsync(ticketId, cancellationToken);
    }

    /// <inheritdoc/>
    public Task ApprovalDecidedAsync(ContentItem ticket, TicketApprovalState state, CancellationToken cancellationToken = default)
        => state == TicketApprovalState.Approved
            ? _services.GetRequiredService<TicketFulfilment>().FulfilWhenReadyAsync(ticket.ContentItemId, cancellationToken)
            : Task.CompletedTask;
}
