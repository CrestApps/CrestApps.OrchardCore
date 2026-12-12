using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;

/// <summary>
/// Adds the inbound sender throttle to the Email tab of an email address: how many emails one sender may send it in a
/// window before the rest are quarantined.
/// </summary>
internal sealed class EmailInboundThrottleDisplayDriver : DisplayDriver<OmnichannelChannelEndpoint>
{
    internal readonly IStringLocalizer S;

    public EmailInboundThrottleDisplayDriver(IStringLocalizer<EmailInboundThrottleDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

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

        if (model.MaxMessages < 0 || model.MaxMessages > EmailInboundThrottleSettings.MaxAllowed)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxMessages), S["Allow between 0 and {0} emails; 0 turns the limit off.", EmailInboundThrottleSettings.MaxAllowed]);
        }

        if (model.MaxMessages > 0 && (model.WindowMinutes < 1 || model.WindowMinutes > EmailInboundThrottleSettings.MaxWindowMinutes))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.WindowMinutes), S["The window is between 1 and {0} minutes.", EmailInboundThrottleSettings.MaxWindowMinutes]);
        }

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();

        settings.InboundThrottle = new EmailInboundThrottleSettings
        {
            MaxMessages = Math.Clamp(model.MaxMessages, 0, EmailInboundThrottleSettings.MaxAllowed),
            WindowMinutes = Math.Clamp(model.WindowMinutes, 1, EmailInboundThrottleSettings.MaxWindowMinutes),
        };

        endpoint.Put(settings);

        return Edit(endpoint, context);
    }

    private static bool IsEmailAddress(OmnichannelChannelEndpoint endpoint)
        => string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.EmailAddress, StringComparison.OrdinalIgnoreCase);
}
