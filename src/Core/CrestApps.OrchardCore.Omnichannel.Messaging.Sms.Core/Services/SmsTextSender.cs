using CrestApps.Core.Services;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Texts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;

/// <summary>
/// The default <see cref="ISmsTextSender"/>.
/// </summary>
public sealed class SmsTextSender : ISmsTextSender
{
    // A message within this time of the person's own last text answers it. It covers a weekend with a holiday; later, it
    // is a new contact that is judged by what it is for.
    private static readonly TimeSpan _answerWindow = TimeSpan.FromDays(7);

    private readonly ISmsDispatcher _dispatcher;
    private readonly OutboundTexts _texts;
    private readonly ICatalog<OmnichannelCampaign> _campaigns;
    private readonly IMessagingContactResolver _contactResolver;
    private readonly IRecentTexts _recentTexts;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmsTextSender"/> class.
    /// </summary>
    /// <param name="dispatcher">Sends through the provider that owns the sending number.</param>
    /// <param name="texts">Asks the outbound rules.</param>
    /// <param name="campaigns">Reads the campaign, which says what its texts are for.</param>
    /// <param name="contactResolver">Finds the contact of a number.</param>
    /// <param name="recentTexts">Knows whether the person wrote lately.</param>
    /// <param name="clock">The clock.</param>
    public SmsTextSender(
        ISmsDispatcher dispatcher,
        OutboundTexts texts,
        ICatalog<OmnichannelCampaign> campaigns,
        IMessagingContactResolver contactResolver,
        IRecentTexts recentTexts,
        IClock clock)
    {
        _dispatcher = dispatcher;
        _texts = texts;
        _campaigns = campaigns;
        _contactResolver = contactResolver;
        _recentTexts = recentTexts;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<MessageDispatchResult> SendAsync(MessagingOutboundMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var (purpose, setBy) = await GetPurposeAsync(message, cancellationToken);

        var contactId = string.IsNullOrEmpty(message.ContactContentItemId)
            ? await _contactResolver.ResolveContactContentItemIdAsync(OmnichannelConstants.Channels.Sms, message.ContactAddress, cancellationToken)
            : message.ContactContentItemId;

        return await SendAsync(
            new OutboundContactRequest
            {
                SourceKey = message.Purpose switch
                {
                    MessagingOutboundPurpose.Reply => MessagingOutboundSources.Reply,
                    MessagingOutboundPurpose.AutoReply => MessagingOutboundSources.AutoReply,
                    MessagingOutboundPurpose.Broadcast => MessagingOutboundSources.Broadcast,
                    _ => MessagingOutboundSources.Automation,
                },
                Purpose = purpose,
                PurposeClaimedBy = setBy,
                Party = string.IsNullOrEmpty(contactId) ? null : new PartyRef(PartyKinds.Contact, contactId),
                CampaignId = message.CampaignId,
                ConversationId = message.ConversationId,
                AttemptKey = string.IsNullOrEmpty(message.AttemptKey) ? $"message:{IdGenerator.GenerateId()}" : message.AttemptKey,
            },
            new SmsMessage
            {
                From = message.ServiceAddress,
                To = message.ContactAddress,
                Body = message.Body,
            },
            message.MediaUrls?.Where(url => !string.IsNullOrWhiteSpace(url)).ToArray() ?? [],
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<MessageDispatchResult> SendAsync(
        OutboundContactRequest request,
        SmsMessage message,
        IReadOnlyList<string> mediaUrls,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(message);

        var permission = await _texts.AuthorizeAsync(request, message, cancellationToken);

        if (!permission.IsAllowed)
        {
            return Refuse(permission);
        }

        var dispatch = mediaUrls is { Count: > 0 }
            ? await _dispatcher.SendAsync(permission.Message, permission.Permit, mediaUrls, cancellationToken)
            : await _dispatcher.SendAsync(permission.Message, permission.Permit, cancellationToken);

        if (!string.Equals(permission.Message.Body, message.Body, StringComparison.Ordinal))
        {
            dispatch.SentBody = permission.Message.Body;
        }

        // The text has left or not by now, so this is kept also when the request that sent it ended.
        await _texts.ReportAsync(permission, dispatch.Succeeded, dispatch.ProviderMessageId, CancellationToken.None);

        return dispatch;
    }

    private static MessageDispatchResult Refuse(OutboundTextPermission permission)
    {
        var reason = new LocalizedString(permission.Decision.ReasonCode ?? nameof(OutboundTexts), permission.Reason ?? permission.Decision.ReasonCode ?? string.Empty);

        if (permission.Decision.NotBeforeUtc is DateTime notBeforeUtc)
        {
            return MessageDispatchResult.Deferred(notBeforeUtc, reason);
        }

        var refused = MessageDispatchResult.Failed(reason);
        refused.ErrorCode = OmnichannelConstants.MessagingErrorCodes.NotPermitted;

        return refused;
    }

    private async Task<(string Purpose, string SetBy)> GetPurposeAsync(MessagingOutboundMessage message, CancellationToken cancellationToken)
    {
        if (message.Purpose == MessagingOutboundPurpose.AutoReply)
        {
            return (ConsentPurposes.ConversationReply, null);
        }

        if (!string.IsNullOrEmpty(message.ContactPurpose))
        {
            return (message.ContactPurpose, message.ContactPurposeSetBy);
        }

        if (message.Purpose is MessagingOutboundPurpose.Reply or MessagingOutboundPurpose.Automation && await AnswersAsync(message, cancellationToken))
        {
            return (ConsentPurposes.ConversationReply, null);
        }

        var campaign = string.IsNullOrEmpty(message.CampaignId)
            ? null
            : await _campaigns.FindByIdAsync(message.CampaignId, cancellationToken);

        return string.IsNullOrEmpty(campaign?.ContactPurpose)
            ? (null, null)
            : (campaign.ContactPurpose, campaign.ContactPurposeSetBy);
    }

    private async Task<bool> AnswersAsync(MessagingOutboundMessage message, CancellationToken cancellationToken)
    {
        if (message.ReplyTo is not null)
        {
            return true;
        }

        return await _recentTexts.HasWrittenAsync(message.ContactAddress, _clock.UtcNow - _answerWindow, cancellationToken);
    }
}
