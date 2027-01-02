using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Telemetry;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;

/// <summary>
/// Applies the carrier keywords to an inbound text. STOP closes the thread, sets the contact's <c>Do not SMS</c>
/// flag (or, when no contact holds the number, records the opt-out against the number) and confirms; START reverses
/// an opt-out and confirms; HELP says who is texting. These are not a product feature: a contact who texts STOP is
/// entitled to a confirmation and to hear nothing further, so the workspace's own automation is silenced for a
/// keyword and the one reply owed is sent here.
/// </summary>
public sealed class SmsKeywordInboundHandler : IMessagingInboundHandler
{
    /// <summary>
    /// The source recorded on an opt-out made by an inbound keyword.
    /// </summary>
    public const string OptOutSource = "SmsKeyword";

    private readonly ISmsTextSender _sender;
    private readonly IContentManager _contentManager;
    private readonly IContactOptOutResolver _optOutResolver;
    private readonly IConsentService _consentService;
    private readonly IEnumerable<IStopRequestService> _stopRequests;
    private readonly SmsKeywordReplySettings _keywordReplySettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmsKeywordInboundHandler"/> class.
    /// </summary>
    /// <param name="sender">Asks the outbound rules and sends the confirmation.</param>
    /// <param name="contentManager">The content manager, used to read the contact's opt-out.</param>
    /// <param name="optOutResolver">The resolver that reads the opt-outs recorded against a number no contact holds.</param>
    /// <param name="keywordReplySettings">The tenant's keyword replies.</param>
    /// <param name="consentService">The consent service every opt-out and opt-in is recorded through.</param>
    /// <param name="stopRequests">Keeps a message that may be a stop for a person to read; empty when the site has no consent records.</param>
    public SmsKeywordInboundHandler(
        ISmsTextSender sender,
        IContentManager contentManager,
        IContactOptOutResolver optOutResolver,
        IOptions<SmsKeywordReplySettings> keywordReplySettings,
        IConsentService consentService,
        IEnumerable<IStopRequestService> stopRequests)
    {
        _sender = sender;
        _contentManager = contentManager;
        _optOutResolver = optOutResolver;
        _keywordReplySettings = keywordReplySettings.Value;
        _consentService = consentService;
        _stopRequests = stopRequests;
    }

    /// <inheritdoc/>
    public int Order => 0;

    /// <inheritdoc/>
    public Task ReceivingAsync(MessagingInboundContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A keyword gets the one reply the carrier rules allow, sent below. An auto-reply on top of it is a second
        // message to someone who has just told us to stop. A message that may be a stop waits for a person too.
        if (IsSms(context)
            && (SmsKeywordPolicy.Classify(context.Message.Content) != SmsKeyword.None
                || OmnichannelSmsComplianceHelper.IsPossibleOptOutRequest(context.Message.Content)))
        {
            context.SuppressAutomatedReplies = true;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task ReceivedAsync(MessagingInboundContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!IsSms(context))
        {
            return;
        }

        var keyword = SmsKeywordPolicy.Classify(context.Message.Content);

        if (keyword == SmsKeyword.None)
        {
            await KeepPossibleStopAsync(context, cancellationToken);

            return;
        }

        var conversation = context.Conversation;

        switch (keyword)
        {
            case SmsKeyword.Stop:
                conversation.Status = ConversationStatus.Closed;
                await SetOptedOutAsync(context, true, cancellationToken);
                MessagingTelemetry.RecordOptOut(OmnichannelConstants.Channels.Sms, MessagingTelemetry.OptOutSources.Keyword, optedOut: true);

                break;

            case SmsKeyword.Start:
                // An opt-in keyword only means "make me reachable again" when the contact is actually opted out.
                // "YES" is one of them and is also the most ordinary answer there is — an automated agent opens
                // by asking a yes/no question, so the customer's "Yes." would otherwise be read as a resubscribe:
                // they get a confirmation they never asked for, landing as a second, unrelated message on top of
                // the agent's real reply. Nothing to reopen means nothing to confirm, so leave the message to the
                // conversation. STOP and HELP stay unconditional — those the carrier rules require us to answer
                // however the thread is going.
                if (!await IsOptedOutAsync(conversation, cancellationToken))
                {
                    return;
                }

                // Reopening is the point: a contact who texts START is asking to be reachable again, and leaving
                // the thread closed would mean their next message arrives with no history attached.
                conversation.Status = ConversationStatus.Open;
                await SetOptedOutAsync(context, false, cancellationToken);
                MessagingTelemetry.RecordOptOut(OmnichannelConstants.Channels.Sms, MessagingTelemetry.OptOutSources.Keyword, optedOut: false);

                break;
        }

        var reply = SmsKeywordPolicy.ReplyFor(keyword, _keywordReplySettings);

        if (string.IsNullOrWhiteSpace(reply))
        {
            return;
        }

        // Not sent through the conversation service, because that one refuses to send to a contact who has opted out, and
        // this confirmation is the one message that must still reach them. The key is the text it answers, so a redelivered
        // text gets one confirmation.
        await _sender.SendAsync(
            new OutboundContactRequest
            {
                SourceKey = OmnichannelOutboundSources.KeywordReply,
                Purpose = ConsentPurposes.ComplianceReply,
                Party = string.IsNullOrEmpty(conversation.ContactContentItemId)
                    ? null
                    : new PartyRef(PartyKinds.Contact, conversation.ContactContentItemId),
                ConversationId = conversation.ItemId,
                AttemptKey = $"keyword-reply:{context.Message.Id}",
            },
            new SmsMessage
            {
                To = conversation.ContactAddress,
                From = conversation.ServiceAddress,
                Body = reply,
            },
            [],
            cancellationToken);
    }

    private static bool IsSms(MessagingInboundContext context)
        => string.Equals(context.Channel?.Name, OmnichannelConstants.Channels.Sms, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Determines whether the conversation's contact, or its number when no contact holds it, is currently opted out
    /// of SMS, which is what makes an opt-in keyword meaningful.
    /// </summary>
    // A message that may be a request to stop is kept for a person to read.
    private async Task KeepPossibleStopAsync(MessagingInboundContext context, CancellationToken cancellationToken)
    {
        if (!OmnichannelSmsComplianceHelper.IsPossibleOptOutRequest(context.Message.Content))
        {
            return;
        }

        foreach (var requests in _stopRequests)
        {
            await requests.AddAsync(new StopRequest
            {
                Channel = ConsentChannels.Sms,
                Address = context.Conversation.ContactAddress,
                Text = context.Message.Content,
                ContactKind = ConsentContactKinds.Contact,
                ContactId = context.Conversation.ContactContentItemId,
            }, cancellationToken);
        }
    }

    private async Task<bool> IsOptedOutAsync(MessagingConversation conversation, CancellationToken cancellationToken)
    {
        if (await _optOutResolver.HasAddressOptedOutAsync(OmnichannelConstants.Channels.Sms, conversation.ContactAddress, cancellationToken))
        {
            return true;
        }

        var contact = await GetContactAsync(conversation);

        // TryGet rather than As: a contact that has never carried the part should read as "not opted out", not
        // have an empty one created on it during what is only a question.
        return contact is not null
            && contact.TryGet<OmnichannelContactPart>(out var contactPart)
            && contactPart.DoNotSms;
    }

    // Recorded through the consent service: the contact's flag when a contact holds the number, and the number itself
    // when nobody on file does, since the person who texted STOP is owed silence on it all the same. An opt-in lifts
    // both. Every send path asks the consent service about it.
    private Task SetOptedOutAsync(MessagingInboundContext context, bool optedOut, CancellationToken cancellationToken)
        => _consentService.RecordAsync(
            ConsentChannels.Sms,
            context.Conversation.ContactAddress,
            new ConsentChange
            {
                OptedOut = optedOut,
                Source = OptOutSource,
                ContactKind = ConsentContactKinds.Contact,
                ContactId = context.Conversation.ContactContentItemId,
                ReceivedUtc = context.Message.CreatedUtc == default ? null : context.Message.CreatedUtc,
            },
            cancellationToken);

    private async Task<ContentItem> GetContactAsync(MessagingConversation conversation)
    {
        if (string.IsNullOrEmpty(conversation.ContactContentItemId))
        {
            return null;
        }

        return await _contentManager.GetAsync(conversation.ContactContentItemId, VersionOptions.Latest);
    }
}
