using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Checks an e-mail address mapping, from the editor and a recipe alike: an address with the e-mail capability, mapped
/// once, and a desk that exists.
/// </summary>
internal sealed class TicketEmailAddressHandler : CatalogEntryHandlerBase<TicketEmailAddress>
{
    private readonly IOmnichannelChannelEndpointManager _endpoints;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly ICatalog<TicketEmailAddress> _mappings;

    internal readonly IStringLocalizer S;

    public TicketEmailAddressHandler(
        IOmnichannelChannelEndpointManager endpoints,
        ICatalog<TicketDesk> desks,
        ICatalog<TicketEmailAddress> mappings,
        IStringLocalizer<TicketEmailAddressHandler> stringLocalizer)
    {
        _endpoints = endpoints;
        _desks = desks;
        _mappings = mappings;
        S = stringLocalizer;
    }

    public override async Task ValidatingAsync(ValidatingContext<TicketEmailAddress> context, CancellationToken cancellationToken = default)
    {
        var mapping = context.Model;

        if (string.IsNullOrEmpty(mapping.AddressId)
            || await _endpoints.FindByIdAsync(mapping.AddressId, cancellationToken) is not { } endpoint
            || !endpoint.HasCapability(OmnichannelConstants.Channels.Email))
        {
            context.Result.Fail(new ValidationResult(S["Choose one of the business's e-mail addresses."], [nameof(TicketEmailAddress.AddressId)]));
        }
        else if ((await _mappings.GetAllAsync(cancellationToken)).Any(other => !string.Equals(other.ItemId, mapping.ItemId, StringComparison.Ordinal) && string.Equals(other.AddressId, mapping.AddressId, StringComparison.Ordinal)))
        {
            context.Result.Fail(new ValidationResult(S["This e-mail address is already mapped to a desk."], [nameof(TicketEmailAddress.AddressId)]));
        }

        if (string.IsNullOrEmpty(mapping.DeskId) || await _desks.FindByIdAsync(mapping.DeskId, cancellationToken) is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the desk the tickets are filed under."], [nameof(TicketEmailAddress.DeskId)]));
        }
    }
}
