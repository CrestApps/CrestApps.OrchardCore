using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Core.Extensions;

/// <summary>
/// Reads the answer out of a completion's response.
/// </summary>
public static class ChatResponseExtensions
{
    /// <summary>
    /// Gets the text the model answered with. A response whose model called tools holds the messages of every round: the
    /// calls, often with no text or with a remark such as "Let me check", their results, and the answer last. So the
    /// answer is the assistant's text after the last call or result, never the first message.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>The answer, or an empty string when the model gave none.</returns>
    public static string GetAnswerText(this ChatResponse response)
    {
        if (response is null)
        {
            return string.Empty;
        }

        var answer = response.Messages
            .Reverse()
            .TakeWhile(message => !IsToolRound(message))
            .Where(message => message.Role == ChatRole.Assistant)
            .Reverse()
            .Select(message => message.Text);

        return string.Concat(answer);
    }

    private static bool IsToolRound(ChatMessage message)
        => message.Role == ChatRole.Tool ||
            message.Contents.Any(content => content is FunctionCallContent or FunctionResultContent);
}
