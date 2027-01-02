using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.ViewModels;
using CrestApps.OrchardCore.OutboundRules.Facts;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Drivers;

/// <summary>
/// Lets an administrator say how a number is registered for texts, for a carrier the site can't ask.
/// </summary>
public sealed class SmsSenderRegistrationDisplayDriver : DisplayDriver<OmnichannelChannelEndpoint>
{
    private static readonly LocalizationSource _textMessagesSource = LocalizationSource.Create<SmsEndpointProviderDisplayDriver>("Text messages");

    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmsSenderRegistrationDisplayDriver"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SmsSenderRegistrationDisplayDriver(
        IClock clock,
        IStringLocalizer<SmsSenderRegistrationDisplayDriver> stringLocalizer)
    {
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(OmnichannelChannelEndpoint endpoint, BuildEditorContext context)
    {
        if (!IsPhoneNumber(endpoint))
        {
            return null;
        }

        return Initialize<SmsSenderRegistrationViewModel>("SmsSenderRegistration_Edit", model =>
        {
            endpoint.TryGet<SmsSenderRegistration>(out var registration);

            model.State = registration?.State;
            model.CampaignId = registration?.CampaignId;
            model.States =
            [
                new(S["Registered"], nameof(SenderRegistrationState.Registered)),
                new(S["Waiting for the carriers"], nameof(SenderRegistrationState.Pending)),
                new(S["Not registered"], nameof(SenderRegistrationState.NotRegistered)),
                new(S["Refused or suspended"], nameof(SenderRegistrationState.Rejected)),
                new(S["This number needs none"], nameof(SenderRegistrationState.NotNeeded)),
            ];
        }).Location(l => l.Zone("Content", "2").Card(_textMessagesSource, "3"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(OmnichannelChannelEndpoint endpoint, UpdateEditorContext context)
    {
        if (!IsPhoneNumber(endpoint))
        {
            return null;
        }

        var model = new SmsSenderRegistrationViewModel();

        if (await context.Updater.TryUpdateModelAsync(model, Prefix))
        {
            endpoint.TryGet<SmsSenderRegistration>(out var known);

            endpoint.Put(new SmsSenderRegistration
            {
                State = model.State,
                CampaignId = string.IsNullOrWhiteSpace(model.CampaignId) ? null : model.CampaignId.Trim(),
                SetUtc = model.State is null ? null : known?.State == model.State ? known.SetUtc : _clock.UtcNow,
            });
        }

        return Edit(endpoint, context);
    }

    private static bool IsPhoneNumber(OmnichannelChannelEndpoint endpoint)
        => string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.PhoneNumber, StringComparison.OrdinalIgnoreCase);
}
