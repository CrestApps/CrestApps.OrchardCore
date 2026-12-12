using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;

/// <summary>
/// Adds the push sources to the Email tab of an email address: the Gmail Pub/Sub topic, the address the provider posts
/// its notifications to, and how the last read and the subscription went.
/// </summary>
internal sealed class EmailPushSourceDisplayDriver : DisplayDriver<OmnichannelChannelEndpoint>
{
    private readonly IEnumerable<IEmailInboundSource> _sources;
    private readonly IEmailPushNotificationUrls _urls;
    private readonly ICatalog<EmailMailboxSyncState> _syncStates;

    internal readonly IStringLocalizer S;

    public EmailPushSourceDisplayDriver(
        IEnumerable<IEmailInboundSource> sources,
        IEmailPushNotificationUrls urls,
        ICatalog<EmailMailboxSyncState> syncStates,
        IStringLocalizer<EmailPushSourceDisplayDriver> stringLocalizer)
    {
        _sources = sources;
        _urls = urls;
        _syncStates = syncStates;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(OmnichannelChannelEndpoint endpoint, BuildEditorContext context)
    {
        if (!IsEmailAddress(endpoint))
        {
            return null;
        }

        return Initialize<EmailPushSourceViewModel>("EmailPushSource_Edit", async model =>
        {
            var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();

            model.InboundMode = settings.InboundMode;
            model.GmailTopicName = settings.Gmail?.TopicName;
            model.OAuthConnected = settings.OAuth?.IsConnected == true;
            model.HasGraph = _sources.Any(source => source.Mode == EmailInboundMode.MicrosoftGraph);
            model.HasGmail = _sources.Any(source => source.Mode == EmailInboundMode.Gmail);
            model.GraphNotificationUrl = model.HasGraph ? await _urls.GetUrlAsync(MicrosoftGraphInboundSource.NotificationsRoute, withKey: false) : null;
            model.GmailPushUrl = model.HasGmail ? await _urls.GetUrlAsync(EmailChannelConstants.GmailPushRoute, withKey: true) : null;

            if (!string.IsNullOrEmpty(endpoint.ItemId) && await _syncStates.FindByIdAsync(endpoint.ItemId) is { } state && settings.InboundMode is EmailInboundMode.MicrosoftGraph or EmailInboundMode.Gmail)
            {
                model.LastSucceededUtc = state.LastSucceededUtc;
                model.LastError = state.ConsecutiveFailures > 0 ? state.LastError : null;
                model.SubscriptionExpiresUtc = state.SubscriptionExpiresUtc;
            }
        }).Location("Content:4%Email;3");
    }

    public override async Task<IDisplayResult> UpdateAsync(OmnichannelChannelEndpoint endpoint, UpdateEditorContext context)
    {
        if (!IsEmailAddress(endpoint))
        {
            return Edit(endpoint, context);
        }

        var model = new EmailPushSourceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();
        var topic = string.IsNullOrWhiteSpace(model.GmailTopicName) ? null : model.GmailTopicName.Trim();

        // Read after the main editor's update: the mode it saved decides what this one requires.
        if (settings.InboundMode == EmailInboundMode.Gmail && (topic is null || !topic.StartsWith("projects/", StringComparison.Ordinal) || !topic.Contains("/topics/", StringComparison.Ordinal)))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.GmailTopicName), S["Enter the full name of the Pub/Sub topic, such as projects/my-project/topics/support-inbox."]);
        }

        settings.Gmail ??= new EmailGmailSettings();
        settings.Gmail.TopicName = topic;
        endpoint.Put(settings);

        return Edit(endpoint, context);
    }

    private static bool IsEmailAddress(OmnichannelChannelEndpoint endpoint)
        => string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.EmailAddress, StringComparison.OrdinalIgnoreCase);
}
