using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// The ticket page's <b>AI assistant</b> panel, on a desk with an assistant: suggest a reply into the composer, for an
/// agent who may answer, and triage, for one who may change the ticket. With AI Suggestions on, the same panel offers its
/// ticket suggestions instead, which the same assistant answers.
/// </summary>
[RequireFeatures(AIFeatureIds.Area)]
internal sealed class TicketAssistantDisplayDriver : ContentPartDisplayDriver<TicketPart>
{
    private readonly TicketAssistant _assistant;
    private readonly ITicketAccessService _access;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    // AI Suggestions is resolved on use: it may be off.
    public TicketAssistantDisplayDriver(
        TicketAssistant assistant,
        ITicketAccessService access,
        IHttpContextAccessor httpContextAccessor,
        IServiceProvider services,
        IStringLocalizer<TicketAssistantDisplayDriver> stringLocalizer)
    {
        _assistant = assistant;
        _access = access;
        _httpContextAccessor = httpContextAccessor;
        _services = services;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(TicketPart part, BuildPartDisplayContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var cancellationToken = _httpContextAccessor.HttpContext?.RequestAborted ?? default;

        if (context.DisplayType != TicketsConstants.DisplayTypes.DetailAdmin
            || user is null
            || await _assistant.SettingsAsync(part.ContentItem) is null)
        {
            return null;
        }

        // The panel of AI Suggestions checks what the user may ask for; a closed ticket can still be summarized.
        if (_services.GetService<IAISuggestionService>() is not null)
        {
            return await _access.CanAsync(user, part.ContentItem, TicketOperation.ViewAssigned, cancellationToken)
                ? Dynamic("AISuggestionsPanel", shape =>
                {
                    shape.Properties["SubjectKind"] = TicketsConstants.RecordKind;
                    shape.Properties["SubjectId"] = part.ContentItem.ContentItemId;
                    shape.Properties["Title"] = S["AI assistant"].Value;
                }).Location(TicketsConstants.DisplayTypes.DetailAdmin, "Sidebar:7")
                : null;
        }

        if (part.ClosedUtc.HasValue)
        {
            return null;
        }

        var canReply = await _access.CanAsync(user, part.ContentItem, TicketOperation.Reply, cancellationToken);
        var canEdit = await _access.CanAsync(user, part.ContentItem, TicketOperation.Edit, cancellationToken);

        if (!canReply && !canEdit)
        {
            return null;
        }

        return Initialize<TicketAssistantViewModel>("TicketPart_Assistant", model =>
        {
            model.TicketId = part.ContentItem.ContentItemId;
            model.CanSuggest = canReply;
            model.CanTriage = canEdit;
        }).Location(TicketsConstants.DisplayTypes.DetailAdmin, "Sidebar:7");
    }
}
