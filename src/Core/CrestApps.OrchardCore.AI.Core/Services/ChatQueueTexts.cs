using System.Text.Json.Nodes;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// The texts of the message queue (<c>chat-queue.js</c>) and of a stopped answer in the user's language. The AI chat,
/// its widgets and the chat interactions all show them, so they are written once here. The chat scripts have English
/// defaults for each of them.
/// </summary>
public sealed class ChatQueueTexts
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatQueueTexts"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatQueueTexts(IStringLocalizer<ChatQueueTexts> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Adds the texts to the configuration of a chat (<c>ai-chat.js</c> or <c>chat-interaction.js</c>), keeping the
    /// values it already has.
    /// </summary>
    /// <param name="chatConfig">The chat configuration.</param>
    public void AddTo(JsonObject chatConfig)
    {
        ArgumentNullException.ThrowIfNull(chatConfig);

        if (chatConfig["stoppedLabel"] is null)
        {
            chatConfig["stoppedLabel"] = S["This answer was stopped before it was finished."].Value;
        }

        if (chatConfig["queueLabels"] is null)
        {
            chatConfig["queueLabels"] = GetQueueLabels();
        }
    }

    private JsonObject GetQueueLabels()
    {
        // The names are those of defaultLabels in chat-queue.js.
        return new JsonObject
        {
            ["list"] = S["Queued messages"].Value,
            ["queued"] = S["Queued"].Value,
            ["waiting"] = S["Sending…"].Value,
            ["steering"] = S["Sending at the next step"].Value,
            ["settling"] = S["Sending…"].Value,
            ["next"] = S["Sending…"].Value,
            ["refused"] = S["Not sent"].Value,
            ["sendNow"] = S["Send now"].Value,

            // The queue script puts the start of the message in place of {0}, so this text reaches it with the placeholder.
            ["sendNowDescription"] = S["Send now, queued message: {0}"].Value,
            ["edit"] = S["Edit queued message"].Value,
            ["remove"] = S["Remove queued message"].Value,
            ["save"] = S["Save"].Value,
            ["cancel"] = S["Cancel"].Value,
            ["showMore"] = S["Show more"].Value,
            ["showLess"] = S["Show less"].Value,
            ["add"] = S["Add to the queue"].Value,
            ["paused"] = S["The queue is paused. Send a message, or choose 'Send now', to go on."].Value,
        };
    }
}
