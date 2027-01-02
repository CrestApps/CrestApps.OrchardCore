using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// A person's open chat: one SignalR connection to the chat hub over a WebSocket, which stays open from message to message as
/// the page of the chat keeps it.
/// </summary>
internal sealed class ChatConnection : IAsyncDisposable
{
    // Ends each SignalR message.
    private const char RecordSeparator = '\u001e';

    private readonly ClientWebSocket _socket = new();
    private readonly StringBuilder _received = new();

    private string _threadId = string.Empty;
    private int _runs;

    public static async Task<ChatConnection> OpenAsync(TestTenant tenant, string cookies)
    {
        var connection = new ChatConnection();
        connection._socket.Options.SetRequestHeader("Cookie", cookies);

        var address = new UriBuilder(new Uri(tenant.BaseAddress, "Communication/Hub/AIChatHub")) { Scheme = "ws" }.Uri;
        await connection._socket.ConnectAsync(address, TestContext.Current.CancellationToken);
        await connection.SendAsync(new JsonObject { ["protocol"] = "json", ["version"] = 1 });
        await connection.ReadAsync();

        return connection;
    }

    /// <summary>
    /// Sends a message to a profile, allows every tool call the chat asks about, and reads the events of the answer until it
    /// ends.
    /// </summary>
    public async Task<List<JsonNode>> SayAsync(string profileId, string message)
    {
        var events = await RunAsync(profileId, new JsonObject
        {
            ["messages"] = new JsonArray(new JsonObject { ["id"] = Guid.NewGuid().ToString("N"), ["role"] = "user", ["content"] = message }),
        });

        while (events[^1]["outcome"]?["interrupts"]?.AsArray() is { Count: > 0 } questions)
        {
            events.AddRange(await RunAsync(profileId, new JsonObject
            {
                ["messages"] = new JsonArray(),
                ["resume"] = new JsonArray([.. questions.Select(question => (JsonNode)new JsonObject
                {
                    ["interruptId"] = question["id"].ToString(),
                    ["status"] = "resolved",
                    ["payload"] = new JsonObject { ["approved"] = true },
                })]),
            }));
        }

        return events;
    }

    private async Task<List<JsonNode>> RunAsync(string profileId, JsonObject input)
    {
        var id = (++_runs).ToString(System.Globalization.CultureInfo.InvariantCulture);

        input["threadId"] = _threadId;
        input["runId"] = Guid.NewGuid().ToString("N");
        input["tools"] = new JsonArray();
        input["context"] = new JsonArray();
        input["forwardedProps"] = new JsonObject { ["profileId"] = profileId };

        await SendAsync(new JsonObject
        {
            ["type"] = 4,
            ["invocationId"] = id,
            ["target"] = "RunAgent",
            ["arguments"] = new JsonArray(input),
        });

        var events = new List<JsonNode>();

        while (true)
        {
            var received = await ReadAsync();

            if (received["invocationId"]?.ToString() != id)
            {
                continue;
            }

            if (received["type"].GetValue<int>() == 3)
            {
                Assert.Null(received["error"]);

                return events;
            }

            var item = received["item"];
            _threadId = item["threadId"]?.ToString() is { Length: > 0 } threadId ? threadId : _threadId;
            events.Add(item);
        }
    }

    public ValueTask DisposeAsync()
    {
        _socket.Dispose();

        return ValueTask.CompletedTask;
    }

    private Task SendAsync(JsonObject message)
        => _socket.SendAsync(Encoding.UTF8.GetBytes(message.ToJsonString() + RecordSeparator), WebSocketMessageType.Text, true, TestContext.Current.CancellationToken);

    private async Task<JsonNode> ReadAsync()
    {
        var buffer = new byte[16 * 1024];
        using var bytes = new MemoryStream();

        while (true)
        {
            var text = _received.ToString();
            var end = text.IndexOf(RecordSeparator, StringComparison.Ordinal);

            if (end >= 0)
            {
                _received.Remove(0, end + 1);

                return JsonNode.Parse(text[..end]);
            }

            bytes.SetLength(0);
            WebSocketReceiveResult result;

            do
            {
                result = await _socket.ReceiveAsync(buffer, TestContext.Current.CancellationToken);
                Assert.NotEqual(WebSocketMessageType.Close, result.MessageType);
                bytes.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            _received.Append(Encoding.UTF8.GetString(bytes.ToArray()));
        }
    }
}
