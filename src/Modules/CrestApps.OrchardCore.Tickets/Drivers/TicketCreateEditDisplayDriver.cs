using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Drivers;

/// <summary>
/// Builds the new-ticket form's cards, in two groups: <see cref="RequestGroup"/> (who the ticket is for and where it
/// goes) and <see cref="MessageGroup"/> (its details and protected information). The Details card holds the ticket
/// type's content editor (its title and fields) above the first message, so no field of the form sits outside a card.
/// </summary>
internal sealed class TicketCreateEditDisplayDriver : DisplayDriver<TicketCreateViewModel>
{
    private static readonly LocalizationSource _requesterSource = LocalizationSource.Create<TicketCreateEditDisplayDriver>("Requester");
    private static readonly LocalizationSource _routingSource = LocalizationSource.Create<TicketCreateEditDisplayDriver>("Routing");
    private static readonly LocalizationSource _protectedInformationSource = LocalizationSource.Create<TicketCreateEditDisplayDriver>("Protected information");
    private static readonly LocalizationSource _detailsSource = LocalizationSource.Create<TicketCreateEditDisplayDriver>("Details");

    /// <summary>
    /// The group of the first cards: who the ticket is for and where it goes.
    /// </summary>
    public const string RequestGroup = "TicketRequest";

    /// <summary>
    /// The group of the cards after them: the ticket's details (its type's fields and first message) and protected
    /// information.
    /// </summary>
    public const string MessageGroup = "TicketMessage";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketCreateEditDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketCreateEditDisplayDriver(IStringLocalizer<TicketCreateEditDisplayDriver> stringLocalizer)
    {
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
            // The ticket type's own editor (its title and fields) opens the Details card. The controller builds it, on a
            // post after this card, so the card reads it when it is rendered.
            Initialize<TicketCreateViewModel>("TicketCreateMessage_Edit", m => Populate(model, m))
                .Processing<TicketCreateViewModel>(m =>
                {
                    m.Editor = model.Editor;

                    return Task.CompletedTask;
                })
                .Location(l => l.Zone("Content", "1").Card(_detailsSource, "10"))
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
