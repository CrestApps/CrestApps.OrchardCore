using System.Security.Claims;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using YesSql;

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
    private readonly IStore _store;

    public ChangePartHandler(ChangePlanTracker tracker, IHttpContextAccessor httpContextAccessor, IStore store)
    {
        _tracker = tracker;
        _httpContextAccessor = httpContextAccessor;
        _store = store;
    }

    public override Task LoadedAsync(LoadContentContext context, ChangePart part)
    {
        _tracker.Remember(context.ContentItem, part);

        return Task.CompletedTask;
    }

    public override Task CreatingAsync(CreateContentContext context, ChangePart part)
        => SettleAsync(context.ContentItem, part);

    public override async Task UpdatingAsync(UpdateContentContext context, ChangePart part)
    {
        // Code of the site that read the ticket with a query of its own (such as erasing a person's data) never loaded it
        // through the content manager, and may have changed it since, so it is compared with what is stored.
        if (!_tracker.Knows(context.ContentItem))
        {
            await RememberStoredAsync(context.ContentItem);
        }

        await SettleAsync(context.ContentItem, part);
    }

    // The change as committed: read in a session of its own, so what is being saved is not seen, and by document id, so
    // the read waits for no other ticket this request wrote. A change that isn't stored is left unknown, so its plan
    // counts as written by who saves it, and as approved by nobody.
    private async Task RememberStoredAsync(ContentItem ticket)
    {
        if (ticket.Id <= 0)
        {
            return;
        }

        await using var session = _store.CreateSession();

        var stored = await session.GetAsync<ContentItem>(ticket.Id);

        if (stored is not null
            && string.Equals(stored.ContentItemId, ticket.ContentItemId, StringComparison.OrdinalIgnoreCase)
            && stored.TryGet<ChangePart>(out var part))
        {
            _tracker.Remember(stored, part);
        }
    }

    private Task SettleAsync(ContentItem ticket, ChangePart part)
    {
        _tracker.Settle(ticket, part, _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier));
        ticket.Apply(part);

        return Task.CompletedTask;
    }
}
