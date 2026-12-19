using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Email.Drivers;

/// <summary>
/// The row of an e-mail address mapping in both admin list layouts, and its editor in two cards: where the mail goes
/// (address, desk, ticket type) and who the senders become.
/// </summary>
internal sealed class TicketEmailAddressDisplayDriver : DisplayDriver<TicketEmailAddress>
{
    private static readonly LocalizationSource _whereTheMailGoesSource = LocalizationSource.Create<TicketEmailAddressDisplayDriver>("Where the mail goes");
    private static readonly LocalizationSource _sendersSource = LocalizationSource.Create<TicketEmailAddressDisplayDriver>("Senders");

    private readonly IOmnichannelChannelEndpointManager _endpoints;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly IContentDefinitionManager _contentDefinitions;

    internal readonly IStringLocalizer S;

    public TicketEmailAddressDisplayDriver(
        IOmnichannelChannelEndpointManager endpoints,
        ICatalog<TicketDesk> desks,
        IContentDefinitionManager contentDefinitions,
        IStringLocalizer<TicketEmailAddressDisplayDriver> stringLocalizer)
    {
        _endpoints = endpoints;
        _desks = desks;
        _contentDefinitions = contentDefinitions;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(TicketEmailAddress mapping, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = mapping.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return Combine(
            View("TicketEmailAddress_Fields_SummaryAdmin", mapping)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<TicketEmailAddressRowViewModel>("TicketEmailAddress_Route_SummaryAdmin", async model =>
            {
                model.Mapping = mapping;
                model.Address = string.IsNullOrEmpty(mapping.AddressId) ? null : (await _endpoints.FindByIdAsync(mapping.AddressId))?.Value;
                model.Desk = string.IsNullOrEmpty(mapping.DeskId) ? null : (await _desks.FindByIdAsync(mapping.DeskId))?.Name;
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Route:5"),
            View("TicketEmailAddress_Buttons_SummaryAdmin", mapping).Location("Actions:5"));
    }

    public override IDisplayResult Edit(TicketEmailAddress mapping, BuildEditorContext context)
        => Combine(
            Initialize<TicketEmailAddressViewModel>("TicketEmailAddressFields_Edit", async model =>
            {
                model.Name = mapping.Name;
                model.AddressId = mapping.AddressId;
                model.DeskId = mapping.DeskId;
                model.TicketType = mapping.TicketType;

                model.Addresses = (await _endpoints.GetAllAsync())
                    .Where(endpoint => endpoint.HasCapability(OmnichannelConstants.Channels.Email))
                    .OrderBy(endpoint => endpoint.Value, StringComparer.OrdinalIgnoreCase)
                    .Select(endpoint => new SelectListItem(endpoint.Value, endpoint.ItemId))
                    .ToArray();

                model.Desks = (await _desks.GetAllAsync())
                    .OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(desk => new SelectListItem(desk.Name, desk.ItemId))
                    .ToArray();

                model.TicketTypes = (await _contentDefinitions.ListTypeDefinitionsAsync())
                    .Where(type => type.Parts.Any(part => part.PartDefinition.Name == TicketsConstants.PartName))
                    .OrderBy(type => type.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .Select(type => new SelectListItem(type.DisplayName, type.Name))
                    .ToArray();
            }).Location(l => l.Zone("Content", "1").Card(_whereTheMailGoesSource, "10")),
            Initialize<TicketEmailAddressSendersViewModel>("TicketEmailAddressSenders_Edit", model =>
            {
                model.CreateContacts = mapping.CreateContacts;
                model.Enabled = mapping.Enabled;
            }).Location(l => l.Zone("Content", "2").Card(_sendersSource, "20")));

    public override async Task<IDisplayResult> UpdateAsync(TicketEmailAddress mapping, UpdateEditorContext context)
    {
        var model = new TicketEmailAddressViewModel();
        var senders = new TicketEmailAddressSendersViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        await context.Updater.TryUpdateModelAsync(senders, Prefix);

        mapping.Name = model.Name?.Trim();
        mapping.AddressId = string.IsNullOrWhiteSpace(model.AddressId) ? null : model.AddressId.Trim();
        mapping.DeskId = string.IsNullOrWhiteSpace(model.DeskId) ? null : model.DeskId.Trim();
        mapping.TicketType = string.IsNullOrWhiteSpace(model.TicketType) ? null : model.TicketType.Trim();
        mapping.CreateContacts = senders.CreateContacts;
        mapping.Enabled = senders.Enabled;

        return Edit(mapping, context);
    }
}
