using System.Text.Json;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Privacy;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.ChatSessions;

/// <summary>
/// Deletes one of the caller's AI conversations and its transcript, as the Delete action of a profile's chat History
/// page does, through the chat session manager, and never the conversation it is answering in. A caller who holds
/// "Delete all chat sessions" can also delete anyone's conversation, as the conversations API does (with its
/// evaluations and the other data the privacy handlers remove, for a request to be forgotten), or every conversation of
/// a profile, as the History page's "Delete all" does (issue 1412, O9).
/// </summary>
public sealed class DeleteAIConversationTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteAIConversation";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "sessionId": {
          "type": "string",
          "description": "The session ID of the conversation to delete, from listAIConversations. Another person's conversation needs the permission to delete all chat sessions."
        },
        "profileId": {
          "type": "string",
          "description": "With allOfProfile, the ID of the profile whose conversations are all deleted, from listAIProfiles."
        },
        "allOfProfile": {
          "type": "boolean",
          "description": "Deletes every conversation of the profile given in profileId, of every person. Needs the permission to delete all chat sessions."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an AI conversation and its transcript by session id: your own, or with the permission to delete all chat sessions anyone's, for example on a request to be forgotten; or every conversation of a profile with allOfProfile. It cannot be undone. The conversation you are chatting in now cannot be deleted.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (AgentToolAuthorization.GetCaller(services) is null)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (arguments.TryGetFirst<bool>("allOfProfile", out var allOfProfile) && allOfProfile)
        {
            arguments.TryGetFirstString("profileId", out var profileId);

            return await DeleteAllAsync(services, profileId, cancellationToken);
        }

        if (!arguments.TryGetFirstString("sessionId", out var sessionId) || string.IsNullOrWhiteSpace(sessionId))
        {
            return "Nothing was deleted: give the session ID of the conversation in sessionId, or profileId with allOfProfile to delete all of a profile's conversations.";
        }

        sessionId = sessionId.Trim();

        if (string.Equals(sessionId, RunningChat.GetSessionId(), StringComparison.Ordinal))
        {
            return "Nothing was deleted: this is the conversation you are chatting in now. Start another chat to delete it, or delete it on the profile's History page.";
        }

        var sessionManager = services.GetRequiredService<IAIChatSessionManager>();
        var session = await sessionManager.FindByIdAsync(sessionId, cancellationToken);

        if (session is null)
        {
            return $"Nothing was deleted: no AI conversation has the session ID '{sessionId}'. Use listAIConversations to find it.";
        }

        var isOwn = string.Equals(session.UserId, RunningChat.GetCallerId(services), StringComparison.Ordinal);

        // Your own conversation needs "Delete chat session", as the History page; anyone's needs "Delete all chat sessions".
        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, isOwn ? AIPermissions.DeleteChatSession : AIPermissions.DeleteAllChatSessions))
        {
            return isOwn
                ? AIToolCallerAuthorization.NotAllowedMessage
                : "Nothing was deleted: this is not one of your own conversations, and deleting another person's needs the permission to delete all chat sessions.";
        }

        var profile = string.IsNullOrEmpty(session.ProfileId) ? null : await services.GetRequiredService<IAIProfileManager>().FindByIdAsync(session.ProfileId, cancellationToken);

        if (profile is null)
        {
            return "Nothing was deleted: the AI profile of this conversation no longer exists.";
        }

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.QueryAnyAIProfile, profile))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        // Another person's conversation goes through the privacy service, as the conversations API deletes it: its
        // evaluations and what the privacy handlers keep about it go with it.
        var privacy = isOwn ? null : services.GetService<AIConversationPrivacyService>();
        var deleted = privacy is not null
            ? await privacy.DeleteAsync(session.SessionId, cancellationToken)
            : await sessionManager.DeleteAsync(session.SessionId, cancellationToken);

        if (!deleted)
        {
            return "Nothing was deleted: the chat session manager could not delete the conversation. Delete it on the profile's History page.";
        }

        return AgentToolResults.Json(new
        {
            deleted = new
            {
                sessionId = session.SessionId,
                title = session.Title,
                profileId = profile.ItemId,
                profile = AIConfigurationGuard.GetTitle(profile),
                owner = isOwn ? "you" : session.UserId,
            },
        });
    }

    private static async Task<string> DeleteAllAsync(IServiceProvider services, string profileId, CancellationToken cancellationToken)
    {
        // As the History page's "Delete all": the permission to delete all chat sessions, and to query the profile.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.DeleteAllChatSessions))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var profile = string.IsNullOrWhiteSpace(profileId)
            ? null
            : await services.GetRequiredService<IAIProfileManager>().FindByIdAsync(profileId.Trim(), cancellationToken);

        if (profile is null)
        {
            return $"Nothing was deleted: no AI profile has the ID '{profileId}'. Use listAIProfiles to find it.";
        }

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.QueryAnyAIProfile, profile))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var sessionManager = services.GetRequiredService<IAIChatSessionManager>();
        var runningSessionId = RunningChat.GetSessionId();

        if (!string.IsNullOrEmpty(runningSessionId) &&
            (await sessionManager.FindByIdAsync(runningSessionId, cancellationToken))?.ProfileId == profile.ItemId)
        {
            return $"Nothing was deleted: the conversation you are chatting in now belongs to '{AIConfigurationGuard.GetTitle(profile)}'. Delete its conversations on the profile's History page.";
        }

        var count = await sessionManager.DeleteAllAsync(profile.ItemId, cancellationToken);

        return AgentToolResults.Json(new
        {
            deletedCount = count,
            profileId = profile.ItemId,
            profile = AIConfigurationGuard.GetTitle(profile),
            note = count == 0 ? "The profile had no conversations to delete." : null,
        });
    }
}
