using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// A conversation with an assistant of the site over its AG-UI address, as another program has one.
/// </summary>
/// <param name="http">A client with the site's address.</param>
/// <param name="token">The access token of the person who chats.</param>
/// <param name="profileId">The id of the assistant's profile.</param>
internal sealed class AssistantChat(HttpClient http, string token, string profileId)
{
    private const string Address = "api/ai/v1/agui";

    private string _threadId;

    /// <summary>
    /// Gets what was said in a turn that is not finished, or <see langword="null"/>.
    /// </summary>
    public string Unfinished { get; private set; }

    /// <summary>
    /// Says something to the assistant.
    /// </summary>
    public Task<ChatTurn> SayAsync(string text, CancellationToken cancellationToken)
        => SendAsync(new JsonObject
        {
            ["messages"] = new JsonArray(new JsonObject { ["id"] = NewId(), ["role"] = "user", ["content"] = text }),
        }, cancellationToken);

    /// <summary>
    /// Answers the questions of the last turn, all at once as the chat does.
    /// </summary>
    public Task<ChatTurn> AnswerAsync(IEnumerable<(ChatQuestion Question, bool Allowed)> answers, CancellationToken cancellationToken)
        => SendAsync(new JsonObject
        {
            ["messages"] = new JsonArray(),
            ["resume"] = new JsonArray([.. answers.Select(answer => new JsonObject
            {
                ["interruptId"] = answer.Question.Id,
                ["status"] = "resolved",
                ["payload"] = new JsonObject { ["approved"] = answer.Allowed },
            })]),
        }, cancellationToken);

    private async Task<ChatTurn> SendAsync(JsonObject input, CancellationToken cancellationToken)
    {
        input["threadId"] = _threadId ?? string.Empty;
        input["runId"] = NewId();
        input["tools"] = new JsonArray();
        input["context"] = new JsonArray();
        input["forwardedProps"] = new JsonObject { ["profileId"] = profileId };

        using var request = new HttpRequestMessage(HttpMethod.Post, Address) { Content = JsonContent.Create(input) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return new ChatTurn(string.Empty, [], $"{Address} answered {(int)response.StatusCode}.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);

        return await ReadAsync(stream, cancellationToken);
    }

    private async Task<ChatTurn> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        IReadOnlyList<ChatQuestion> questions = [];
        string error = null;
        var isFinished = false;
        string message = null;

        await foreach (var item in SseParser.Create(stream).EnumerateAsync(cancellationToken))
        {
            if (JsonNode.Parse(item.Data) is not JsonObject data)
            {
                continue;
            }

            switch (data["type"]?.GetValue<string>())
            {
                case "RUN_STARTED":
                    _threadId = data["threadId"]?.GetValue<string>() ?? _threadId;
                    break;

                case "TEXT_MESSAGE_CONTENT":
                    // What is written before and after a call are two paragraphs.
                    if (message is not null && message != data["messageId"]?.GetValue<string>())
                    {
                        text.Append("\n\n");
                    }

                    message = data["messageId"]?.GetValue<string>();
                    text.Append(data["delta"]?.GetValue<string>());
                    Unfinished = text.ToString();
                    break;

                case "CUSTOM" when data["name"]?.GetValue<string>() == "crestapps.message_replaced":
                    text.Clear().Append(data["value"]?["content"]?.GetValue<string>());
                    Unfinished = text.ToString();
                    break;

                case "CUSTOM" when data["name"]?.GetValue<string>() == "crestapps.turn_failed":
                    error = "The chat said that the turn failed.";
                    break;

                case "RUN_FINISHED":
                    isFinished = true;
                    questions = [.. (data["outcome"]?["interrupts"]?.AsArray() ?? []).Select(ReadQuestion)];
                    break;

                case "RUN_ERROR":
                    isFinished = true;
                    error = $"{data["code"]}: {data["message"]}";
                    break;
            }
        }

        Unfinished = null;

        return new ChatTurn(text.ToString(), questions, error ?? (isFinished ? null : "The answer broke off."));
    }

    private static ChatQuestion ReadQuestion(JsonNode interrupt)
        => new(
            interrupt["id"].GetValue<string>(),
            interrupt["toolCallId"]?.GetValue<string>(),
            interrupt["metadata"]?["toolName"]?.GetValue<string>(),
            interrupt["metadata"]?["arguments"]?.DeepClone() as JsonObject ?? []);

    private static string NewId()
        => Guid.NewGuid().ToString("n");
}
