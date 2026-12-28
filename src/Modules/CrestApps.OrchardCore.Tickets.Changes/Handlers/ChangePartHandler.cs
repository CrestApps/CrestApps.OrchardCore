using System.Security.Claims;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;

namespace CrestApps.OrchardCore.Tickets.Changes.Handlers;

/// <summary>
/// Runs <see cref="ChangePlanTracker"/> on every save of a change through the content manager, so the page, the ticket
/// templates, an import, a recipe and a workflow all follow the same rule: a plan nobody but its writer approved is
/// never a standard change template.
/// </summary>
internal sealed class ChangePartHandler : ContentPartHandler<ChangePart>
{
    private readonly ChangePlanTracker _tracker;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ChangePartHandler(ChangePlanTracker tracker, IHttpContextAccessor httpContextAccessor)
    {
        _tracker = tracker;
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task LoadedAsync(LoadContentContext context, ChangePart part)
    {
        _tracker.Remember(context.ContentItem, part);

        return Task.CompletedTask;
    }

    public override Task CreatingAsync(CreateContentContext context, ChangePart part)
        => SettleAsync(context.ContentItem, part);

    public override Task UpdatingAsync(UpdateContentContext context, ChangePart part)
    {
        // Code of the site that read the ticket with a query of its own (such as erasing a person's data) never loaded it
        // through the content manager; what it holds is what is stored.
        if (!_tracker.Knows(context.ContentItem))
        {
            _tracker.Remember(context.ContentItem, part);
        }

        return SettleAsync(context.ContentItem, part);
    }

    private Task SettleAsync(ContentItem ticket, ChangePart part)
    {
        _tracker.Settle(ticket, part, _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier));
        ticket.Apply(part);

        return Task.CompletedTask;
    }
}
