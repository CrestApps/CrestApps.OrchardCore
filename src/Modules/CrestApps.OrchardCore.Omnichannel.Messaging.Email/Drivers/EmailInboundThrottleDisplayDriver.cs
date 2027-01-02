using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;

/// <summary>
/// Adds the inbound sender throttle to the Email tab of an email address: how many emails one sender may send it in a
/// window before the rest are quarantined.
/// </summary>
internal sealed class EmailInboundThrottleDisplayDriver : DisplayDriver<OmnichannelChannelEndpoint>
{
    public override IDisplayResult Edit(OmnichannelChannelEndpoint endpoint, BuildEditorContext context)
    {
        if (!IsEmailAddress(endpoint))
        {
            return null;
        }

        return Initialize<EmailInboundThrottleViewModel>("EmailInboundThrottle_Edit", model =>
        {
            var throttle = endpoint.TryGet<EmailAddressSettings>(out var settings) && settings.InboundThrottle is { } stored
                ? stored
                : new EmailInboundThrottleSettings();

            model.MaxMessages = throttle.MaxMessages;
            model.WindowMinutes = throttle.WindowMinutes > 0 ? throttle.WindowMinutes : EmailInboundThrottleSettings.DefaultWindowMinutes;
        }).Location("Content:2%Email;3");
    }

    public override async Task<IDisplayResult> UpdateAsync(OmnichannelChannelEndpoint endpoint, UpdateEditorContext context)
    {
        if (!IsEmailAddress(endpoint))
        {
            return Edit(endpoint, context);
        }

        var model = new EmailInboundThrottleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();

        // The values are kept as typed, so the address's rules (EmailAddressSettingsRule) refuse a limit or a window out
        // of range. The window only counts while the limit is on, so an unused one is brought into range instead.
        settings.InboundThrottle = new EmailInboundThrottleSettings
        {
            MaxMessages = model.MaxMessages,
            WindowMinutes = model.MaxMessages > 0
                ? model.WindowMinutes
                : Math.Clamp(model.WindowMinutes, 1, EmailInboundThrottleSettings.MaxWindowMinutes),
        };

        endpoint.Put(settings);

        return Edit(endpoint, context);
    }

    private static bool IsEmailAddress(OmnichannelChannelEndpoint endpoint)
        => string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.EmailAddress, StringComparison.OrdinalIgnoreCase);
}
