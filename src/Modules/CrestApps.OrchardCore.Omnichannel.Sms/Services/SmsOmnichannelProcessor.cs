using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Telemetry;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Services;

/// <summary>
/// Represents the sms omnichannel processor.
/// </summary>
public sealed class SmsOmnichannelProcessor : IOmnichannelProcessor
{
    private readonly IAIChatSessionManager _aIChatSessionManager;
    private readonly IAIChatSessionPromptStore _promptStore;
    private readonly IAIProfileManager _profileManager;
    private readonly ICatalog<OmnichannelCampaign> _campaignCatalog;
    private readonly ISubjectFlowSettingsService _subjectFlowSettingsService;
    private readonly ICatalog<OmnichannelChannelEndpoint> _channelEndpointCatalog;
    private readonly AutomatedTextSender _texts;
    private readonly IAIProfileTextRenderer _textRenderer;
    private readonly IContentManager _contentManager;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmsOmnichannelProcessor"/> class.
    /// </summary>
    /// <param name="aIChatSessionManager">The AI chat session manager.</param>
    /// <param name="promptStore">The prompt store.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="campaignCatalog">The campaign catalog.</param>
    /// <param name="subjectFlowSettingsService">The subject flow settings service.</param>
    /// <param name="channelEndpointCatalog">The channel endpoint catalog.</param>
    /// <param name="texts">Asks the outbound rules and sends.</param>
    /// <param name="textRenderer">Renders the opening message the profile's author wrote.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SmsOmnichannelProcessor(
        IAIChatSessionManager aIChatSessionManager,
        IAIChatSessionPromptStore promptStore,
        IAIProfileManager profileManager,
        ICatalog<OmnichannelCampaign> campaignCatalog,
        ISubjectFlowSettingsService subjectFlowSettingsService,
        ICatalog<OmnichannelChannelEndpoint> channelEndpointCatalog,
        AutomatedTextSender texts,
        IAIProfileTextRenderer textRenderer,
        IContentManager contentManager,
        IClock clock,
        IStringLocalizer<SmsOmnichannelProcessor> stringLocalizer)
    {
        _aIChatSessionManager = aIChatSessionManager;
        _promptStore = promptStore;
        _profileManager = profileManager;
        _campaignCatalog = campaignCatalog;
        _subjectFlowSettingsService = subjectFlowSettingsService;
        _channelEndpointCatalog = channelEndpointCatalog;
        _texts = texts;
        _textRenderer = textRenderer;
        _contentManager = contentManager;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the channel.
    /// </summary>
    public string Channel { get; } = OmnichannelConstants.Channels.Sms;

    /// <summary>
    /// Asynchronously performs the start operation.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task StartAsync(OmnichannelActivity activity, CancellationToken cancellationToken)
    {
        var result = MessagingTelemetry.ResultError;

        try
        {
            result = await StartCoreAsync(activity, cancellationToken);
        }
        catch (OmnichannelActivityDeferredException)
        {
            result = MessagingTelemetry.ActivityStartResults.Deferred;

            throw;
        }
        catch (OmnichannelActivityRefusedException)
        {
            result = MessagingTelemetry.ActivityStartResults.NotPermitted;

            throw;
        }
        finally
        {
            MessagingTelemetry.RecordActivityStart(OmnichannelConstants.Channels.Sms, MessagingTelemetry.ActivityStartResults.TriggerAutomated, result);
        }

        if (result == MessagingTelemetry.ActivityStartResults.SendFailed)
        {
            throw new InvalidOperationException("Failed to send SMS for an automated activity.");
        }
    }

    private async Task<string> StartCoreAsync(OmnichannelActivity activity, CancellationToken cancellationToken)
    {
        AIChatSession chatSession = null;

        if (!string.IsNullOrWhiteSpace(activity.AISessionId))
        {
            chatSession = await _aIChatSessionManager.FindByIdAsync(activity.AISessionId, cancellationToken);
        }

        var flowSettings = await FindFlowSettingsAsync(activity.SubjectContentType, cancellationToken)
            ?? throw new InvalidOperationException($"Unable to find subject flow settings for the activity '{activity.ItemId}' and subject '{activity.SubjectContentType}'.");

        var profileId = string.IsNullOrWhiteSpace(activity.AIProfileId)
            ? flowSettings.ProfileId
            : activity.AIProfileId;

        var profile = await _profileManager.FindByIdAsync(profileId, cancellationToken)
            ?? throw new InvalidOperationException($"Unable to find the AI profile '{profileId}' for the activity '{activity.ItemId}'.");

        if (profile.Type != AIProfileType.Chat)
        {
            throw new InvalidOperationException($"The AI profile '{profile.ItemId}' must be a chat profile.");
        }

        var profileMetadata = profile.GetOrCreate<AIProfileMetadata>();
        var initialPromptPattern = profileMetadata.InitialPrompt?.Trim();

        if (string.IsNullOrWhiteSpace(initialPromptPattern))
        {
            throw new InvalidOperationException($"The AI profile '{profile.ItemId}' must have Start the conversation automatically enabled, with an opening message.");
        }

        var campaign = string.IsNullOrWhiteSpace(activity.CampaignId)
            ? null
            : await _campaignCatalog.FindByIdAsync(activity.CampaignId, cancellationToken);

        if (chatSession is null)
        {
            chatSession = new AIChatSession
            {
                SessionId = UniqueId.GenerateId(),
                ProfileId = profile.ItemId,
                CreatedUtc = _clock.UtcNow,
                LastActivityUtc = _clock.UtcNow,
                Title = S["Automated SMS activity"],
            };
        }

        var contact = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

        var templateContext = new Dictionary<string, object>
        {
            ["Activity"] = activity,
            ["Contact"] = contact,
            ["FlowSettings"] = flowSettings,
            ["Profile"] = profile,
            ["Session"] = chatSession,
        };

        if (campaign is not null)
        {
            templateContext["Campaign"] = campaign;
        }

        var initialPrompt = await _textRenderer.RenderAsync(initialPromptPattern, templateContext);

        initialPrompt = initialPrompt?.Trim();

        if (string.IsNullOrEmpty(initialPrompt))
        {
            throw new InvalidOperationException("The initial generated prompt is empty.");
        }

        var message = new SmsMessage
        {
            To = activity.PreferredDestination,
            Body = initialPrompt,
        };

        if (!string.IsNullOrEmpty(activity.ChannelEndpointId))
        {
            var endpoint = await _channelEndpointCatalog.FindByIdAsync(activity.ChannelEndpointId, cancellationToken);

            if (endpoint is not null && endpoint.Channel == activity.Channel)
            {
                message.From = endpoint.Value;
            }
        }

        // Asked right before the carrier, so it holds for every way in: the scheduler, a retry and the "Place Call or Send
        // Message" workflow task. The text leaves through the provider that owns the activity's number, not the tenant
        // default, so a number on a second carrier opens the conversation from the number the customer will reply to.
        var sent = await _texts.SendAsync(activity, OmnichannelOutboundSources.AIText, GetAttemptKey(activity), message, cancellationToken);

        if (sent.IsRefused)
        {
            throw sent.Decision.GetRetryUtc() is DateTime retryUtc
                ? new OmnichannelActivityDeferredException(retryUtc, sent.Reason)
                : new OmnichannelActivityRefusedException(sent.Decision.ReasonCode, sent.Reason);
        }

        if (sent.Succeeded || sent.WasSentBefore)
        {
            await _promptStore.CreateAsync(new AIChatSessionPrompt
            {
                ItemId = UniqueId.GenerateId(),
                SessionId = chatSession.SessionId,
                Role = ChatRole.Assistant,
                Content = sent.Body,
                // Stamp the opening message so it orders before the customer's first reply. Without a time it
                // defaults to DateTime.MinValue and sorts ahead of every later message, corrupting the owed-reply
                // scan and the transcript for the rest of the conversation.
                CreatedUtc = _clock.UtcNow,
            }, cancellationToken);

            chatSession.LastActivityUtc = _clock.UtcNow;

            await _aIChatSessionManager.SaveAsync(chatSession, cancellationToken);

            // Update the activity with the AI session details.
            activity.AISessionId = chatSession.SessionId;
            activity.Status = ActivityStatus.AwaitingCustomerAnswer;

            if (OmnichannelAutomationHelper.HasNoResponseTimeout(flowSettings))
            {
                activity.ScheduledUtc = OmnichannelAutomationHelper.ResolveNoResponseDeadline(
                    flowSettings,
                    _clock.UtcNow);
            }

            return MessagingTelemetry.ActivityStartResults.Started;
        }

        // The caller throws, after the failed start is counted.
        return MessagingTelemetry.ActivityStartResults.SendFailed;
    }

    // The same opening message keeps its key until it is recorded as sent, so an activity that is started twice texts once.
    private static string GetAttemptKey(OmnichannelActivity activity)
        => string.Create(CultureInfo.InvariantCulture, $"ai-text:{activity.ItemId}:{activity.ProcessingAttempts}");

    private async Task<SubjectFlowSettings> FindFlowSettingsAsync(
        string subjectContentType,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subjectContentType))
        {
            return null;
        }

        return await _subjectFlowSettingsService.FindConfiguredFlowSettingsAsync(subjectContentType, cancellationToken);
    }
}
