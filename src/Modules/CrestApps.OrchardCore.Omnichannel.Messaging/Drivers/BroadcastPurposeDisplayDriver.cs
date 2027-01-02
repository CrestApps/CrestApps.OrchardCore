using System.Text.Json;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.ViewModels;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Drivers;

/// <summary>
/// Asks what a broadcast by text is for, which decides the calling rules each recipient's text has to follow.
/// </summary>
internal sealed class BroadcastPurposeDisplayDriver : DisplayDriver<BroadcastCreateViewModel>
{
    private static readonly string _textChannels = JsonSerializer.Serialize(new[] { OmnichannelConstants.Channels.Sms });

    private readonly OutboundPurposeClaims _claims;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BroadcastPurposeDisplayDriver"/> class.
    /// </summary>
    /// <param name="claims">What a person may say texts are for.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BroadcastPurposeDisplayDriver(
        OutboundPurposeClaims claims,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<BroadcastPurposeDisplayDriver> stringLocalizer)
    {
        _claims = claims;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(BroadcastCreateViewModel broadcast, BuildEditorContext context)
        => Initialize<OutboundPurposeViewModel>("OutboundPurpose_Edit", async model =>
        {
            await _claims.PopulateAsync(model, _httpContextAccessor.HttpContext?.User, broadcast.ContactPurpose);

            // Only texts follow the calling rules, so the page's script shows the field for an address that sends them.
            model.RowAttributes["class"] = "d-none";
            model.RowAttributes["data-messaging-channel-line"] = string.Empty;
            model.RowAttributes["data-endpoint-select"] = "#endpoint-select";
            model.RowAttributes["data-endpoint-channels"] = JsonSerializer.Serialize(broadcast.EndpointChannels);
            model.RowAttributes["data-line-channels"] = _textChannels;
        }).Location(l => l.Zone("Content", "1.5").Card(CommonLocalizationSources.General, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(BroadcastCreateViewModel broadcast, UpdateEditorContext context)
    {
        var model = new OutboundPurposeViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix, field => field.ContactPurpose);

        var claim = await _claims.ClaimAsync(_httpContextAccessor.HttpContext?.User, model.ContactPurpose, new OutboundPurposeClaim(null, null, null));

        if (claim is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ContactPurpose), S["You can't choose this purpose. Only people who can manage the outbound rules can choose something else than marketing."]);
        }
        else
        {
            broadcast.ContactPurpose = claim.Purpose;
            broadcast.ContactPurposeSetBy = claim.SetBy;
        }

        return Edit(broadcast, context);
    }

    // The page posts its fields without a prefix.
    /// <inheritdoc/>
    protected override void BuildPrefix(BroadcastCreateViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
