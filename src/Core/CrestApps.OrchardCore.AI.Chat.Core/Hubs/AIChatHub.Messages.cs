using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.AGUI;
using CrestApps.Core.AI.Chat.Hubs;
using CrestApps.Core.AI.Chat.Models;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Exceptions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.ResponseHandling;
using CrestApps.Core.AI.Security;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Hubs;

/// <content>
/// The messages the hub tells the people chatting, in their language.
/// </content>
public partial class AIChatHub
{
    /// <inheritdoc/>
    protected override string GetPromptBlockedMessage()
        => S["Your message could not be processed. Please rephrase and try again."].Value;

    /// <inheritdoc/>
    protected override string GetOutputBlockedMessage()
        => S["I'm unable to provide a response to that request. Please try a different question."].Value;

    protected override string GetRequiredFieldMessage(string fieldName)
        => S["{0} is required.", fieldName].Value;

    protected override string GetProfileNotFoundMessage()
        => S["Profile not found."].Value;

    protected override string GetSessionNotFoundMessage()
        => S["Session not found."].Value;

    protected override string GetNotAuthorizedMessage()
        => _isSignInCurrent
            ? S["You are not authorized to interact with the given profile."].Value
            : S["Your account has changed since you signed in. Sign in again to go on with this chat."].Value;

    /// <summary>
    /// Gets the message shown when a caller is throttled while starting a new chat session.
    /// </summary>
    /// <param name="result">The rate-limit result.</param>
    /// <remarks>
    /// The message deliberately discloses neither the configured limit, the current count, nor the
    /// retry delay: those values let an abuser tune their traffic to sit just under the throttle. It
    /// still tells a legitimate visitor what happened and that waiting resolves it.
    /// </remarks>
    protected override string GetSessionStartRateLimitMessage(RateLimitResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return S["You've reached the limit for starting new chats. Please wait a few minutes and try again."].Value;
    }

    protected override string GetFriendlyErrorMessage(Exception ex)
        => AIHubErrorMessageHelper.GetFriendlyErrorMessage(ex, S).Value;

    protected override string GetOnlyChatProfilesMessage()
        => S["Only chat profiles can start chat sessions."].Value;

    protected override string GetConversationNotEnabledMessage()
        => S["Conversation mode is not enabled for this profile."].Value;

    protected override string GetNoSttDeploymentMessage()
        => S["No speech-to-text deployment is configured."].Value;

    protected override string GetNoTtsDeploymentMessage()
        => S["No text-to-speech deployment is configured."].Value;

    protected override string GetSttDeploymentNotFoundMessage()
        => S["The configured speech-to-text deployment was not found."].Value;

    protected override string GetTtsDeploymentNotFoundMessage()
        => S["The configured text-to-speech deployment was not found."].Value;

    protected override string GetTtsNotEnabledMessage()
        => S["Text-to-speech is not enabled for this profile."].Value;

    protected override string GetSpeechTextTooLongMessage()
        => S["This message is too long to read aloud."].Value;

    protected override string GetConversationErrorMessage()
        => S["An error occurred during the conversation. Please try again."].Value;

    protected override string GetNotificationActionErrorMessage()
        => S["An error occurred while processing your action. Please try again."].Value;

    protected override string GetTranscriptionErrorMessage(Exception ex = null)
        => S["An error occurred while transcribing the audio. Please try again."].Value;

    protected override string GetSpeechSynthesisErrorMessage(Exception ex = null)
        => S["An error occurred while synthesizing speech. Please try again."].Value;
}
