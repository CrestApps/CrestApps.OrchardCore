using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Tickets.Drivers;

/// <summary>
/// Builds the new-ticket form's own rows as cards. The ticket type's content editor sits between the two groups and is
/// not grouped in cards, so the cards come in two groups, <see cref="RequestGroup"/> above it and
/// <see cref="MessageGroup"/> below it.
/// </summary>
internal sealed class TicketCreateEditDisplayDriver : DisplayDriver<TicketCreateViewModel>
{
    private static readonly LocalizationSource _requesterSource = LocalizationSource.Create<TicketCreateEditDisplayDriver>("Requester");
    private static readonly LocalizationSource _routingSource = LocalizationSource.Create<TicketCreateEditDisplayDriver>("Routing");
    private static readonly LocalizationSource _messageSource = LocalizationSource.Create<TicketCreateEditDisplayDriver>("Message");
    private static readonly LocalizationSource _protectedInformationSource = LocalizationSource.Create<TicketCreateEditDisplayDriver>("Protected information");

    /// <summary>
    /// The group of the cards above the ticket type's fields: who the ticket is for and where it goes.
    /// </summary>
    public const string RequestGroup = "TicketRequest";

    /// <summary>
    /// The group of the cards below the ticket type's fields: the first message and protected information.
    /// </summary>
    public const string MessageGroup = "TicketMessage";

    private readonly TicketRequesterAccess _requesterAccess;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketCreateEditDisplayDriver"/> class.
    /// </summary>
    /// <param name="requesterAccess">Says whom the user may open a ticket for.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketCreateEditDisplayDriver(
        TicketRequesterAccess requesterAccess,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<TicketCreateEditDisplayDriver> stringLocalizer)
    {
        _requesterAccess = requesterAccess;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(TicketCreateViewModel model, BuildEditorContext context)
    {
        return Combine(
            Initialize<TicketCreateViewModel>("TicketCreateRequester_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "1").Card(_requesterSource, "10"))
                .OnGroup(RequestGroup),
            Initialize<TicketCreateViewModel>("TicketCreateRouting_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "2").Card(_routingSource, "20"))
                .OnGroup(RequestGroup),
            Initialize<TicketCreateViewModel>("TicketCreateMessage_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "1").Card(_messageSource, "10"))
                .OnGroup(MessageGroup),
            Initialize<TicketCreateViewModel>("TicketCreateProtected_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "2").Card(_protectedInformationSource, "20"))
                .OnGroup(MessageGroup));
    }

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(TicketCreateViewModel model, UpdateEditorContext context)
    {
        if (context.GroupId == RequestGroup)
        {
            await context.Updater.TryUpdateModelAsync(model, Prefix, m => m.Requester, m => m.RequesterName, m => m.RequesterEmail, m => m.CategoryId, m => m.DeskId, m => m.PriorityId);

            var httpContext = _httpContextAccessor.HttpContext;

            // Checked before the form is built again, which would show the name.
            if (PartyRef.TryParse(model.Requester, out var requester) && !await _requesterAccess.MayChooseAsync(httpContext.User, requester, httpContext.RequestAborted))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Requester), S["You may not choose that requester."]);
                model.Requester = null;
            }
        }
        else if (context.GroupId == MessageGroup)
        {
            await context.Updater.TryUpdateModelAsync(model, Prefix, m => m.Body, m => m.ProtectedLabel, m => m.ProtectedValue);
        }

        return Edit(model, context);
    }

    // The fields keep the names the page posts, which the controller validates.
    protected override void BuildPrefix(TicketCreateViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Populate(TicketCreateViewModel source, TicketCreateViewModel model)
    {
        model.ContentType = source.ContentType;
        model.Requester = source.Requester;
        model.RequesterName = source.RequesterName;
        model.RequesterEmail = source.RequesterEmail;
        model.CategoryId = source.CategoryId;
        model.Categories = source.Categories;
        model.CategoryRequired = source.CategoryRequired;
        model.DeskId = source.DeskId;
        model.Desks = source.Desks;
        model.PriorityId = source.PriorityId;
        model.Priorities = source.Priorities;
        model.Body = source.Body;
        model.CanAttach = source.CanAttach;
        model.ProtectedLabel = source.ProtectedLabel;
    }
}
