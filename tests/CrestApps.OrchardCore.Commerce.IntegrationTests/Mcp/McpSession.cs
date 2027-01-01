using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// An MCP client over HTTP, as an assistant's: it sends the <c>initialize</c> handshake and keeps the session the server
/// hands out, or goes on without one when the server hands out none.
/// </summary>
internal sealed class McpSession : IDisposable
{
    private const string ProtocolVersion = "2025-06-18";

    private readonly HttpClient _http;
    private readonly Uri _endpoint;
    private int _lastId;

    private McpSession(HttpClient http, Uri endpoint)
    {
        _http = http;
        _endpoint = endpoint;
    }

    /// <summary>
    /// Gets the id of the session, or <see langword="null"/> when the server serves each request on its own.
    /// </summary>
    public string Id { get; private set; }

    /// <summary>
    /// Gets or sets the name of the signals the site gives when a request of the client arrives, and waits for before it
    /// handles the request; <see langword="null"/> when it does not wait.
    /// </summary>
    public string WaitsOnArrival { get; set; }

    /// <summary>
    /// Gets or sets the text of a note the site saves itself for each request of the client, before the MCP server gets it;
    /// <see langword="null"/> when it saves none.
    /// </summary>
    public string WritesOnArrival { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site reads something itself for each request, before the MCP endpoint.
    /// </summary>
    public bool ReadsOnArrival { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether what the site saves itself for a request (<see cref="WritesOnArrival"/>) can't
    /// be committed.
    /// </summary>
    public bool FailsToCommitOnArrival { get; set; }

    /// <summary>
    /// Gets or sets what the client does as soon as it has the answer to a request, before the response ends.
    /// </summary>
    public Action Answered { get; set; }

    /// <summary>
    /// Connects to the MCP server of a tenant.
    /// </summary>
    /// <param name="siteAddress">The address of the tenant, ending with a slash.</param>
    /// <param name="apiKey">The key to send, or <see langword="null"/> to send none.</param>
    /// <param name="language">The language to ask for, or <see langword="null"/>.</param>
    /// <returns>The connected client.</returns>
    public static async Task<McpSession> ConnectAsync(Uri siteAddress, string apiKey, string language = null)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        http.DefaultRequestHeaders.Accept.ParseAdd("text/event-stream");

        if (apiKey is not null)
        {
            http.DefaultRequestHeaders.Authorization = new("Bearer", apiKey);
        }

        if (language is not null)
        {
            http.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        }

        var session = new McpSession(http, new Uri(siteAddress, "mcp"));

        await session.RequestAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = ProtocolVersion,
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "test", ["version"] = "1" },
        });

        await session.NotifyAsync("notifications/initialized");

        return session;
    }

    /// <summary>
    /// Calls a tool.
    /// </summary>
    /// <param name="name">The name of the tool.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="connection">Closes the connection of the call when it is canceled, without telling the server to cancel it.</param>
    /// <returns>The tool's answer.</returns>
    public async Task<McpToolAnswer> CallToolAsync(string name, JsonObject arguments, CancellationTokenSource connection = null)
    {
        var response = await RequestAsync("tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments }, connection);
        var result = response["result"] ?? throw new InvalidOperationException($"The call of '{name}' got no result: {response.ToJsonString()}");

        return new McpToolAnswer(result["isError"]?.GetValue<bool>() == true, result["content"]?[0]?["text"]?.GetValue<string>());
    }

    /// <summary>
    /// Opens the stream the server sends its own messages over.
    /// </summary>
    /// <returns>The response, which stays open until it is disposed.</returns>
    public async Task<HttpResponseMessage> OpenStreamAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _endpoint);
        AddHeaders(request);
        request.Headers.Add("MCP-Protocol-Version", ProtocolVersion);

        var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);

        return response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Asks the server to cancel the last request that was sent.
    /// </summary>
    /// <returns>A task.</returns>
    public Task CancelLastRequestAsync()
        => NotifyAsync("notifications/cancelled", new JsonObject { ["requestId"] = _lastId, ["reason"] = "test" });

    /// <summary>
    /// Sends a request and reads its answer.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="connection">Closes the connection of the request when it is canceled.</param>
    /// <returns>The JSON-RPC response.</returns>
    public async Task<JsonNode> RequestAsync(string method, JsonObject parameters, CancellationTokenSource connection = null)
    {
        var cancellationToken = connection?.Token ?? CancellationToken.None;

        using var response = await SendAsync(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = Interlocked.Increment(ref _lastId),
            ["method"] = method,
            ["params"] = parameters,
        }, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{method} answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }

        if (response.Headers.TryGetValues("Mcp-Session-Id", out var ids))
        {
            Id = ids.Single();
        }

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken));
        JsonNode answer = null;

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                answer = JsonNode.Parse(line["data: ".Length..]);
                Answered?.Invoke();
            }
        }

        return answer ?? throw new InvalidOperationException($"{method} got no answer.");
    }

    /// <inheritdoc/>
    public void Dispose()
        => _http.Dispose();

    private async Task NotifyAsync(string method, JsonObject parameters = null)
    {
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method };

        if (parameters is not null)
        {
            message["params"] = parameters;
        }

        using var response = await SendAsync(message, CancellationToken.None);

        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage> SendAsync(JsonObject message, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint) { Content = JsonContent.Create(message) };

        AddHeaders(request);

        if (message["method"].GetValue<string>() != "initialize")
        {
            request.Headers.Add("MCP-Protocol-Version", ProtocolVersion);
        }

        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private void AddHeaders(HttpRequestMessage request)
    {
        if (Id is not null)
        {
            request.Headers.Add("Mcp-Session-Id", Id);
        }

        if (WaitsOnArrival is not null)
        {
            request.Headers.Add(McpSiteFixture.WaitOnArrivalHeader, WaitsOnArrival);
        }

        if (ReadsOnArrival)
        {
            request.Headers.Add(McpSiteFixture.ReadOnArrivalHeader, "true");
        }

        if (WritesOnArrival is not null)
        {
            request.Headers.Add(McpSiteFixture.WriteOnArrivalHeader, WritesOnArrival);

            if (FailsToCommitOnArrival)
            {
                request.Headers.Add(McpSiteFixture.FailToCommitHeader, "true");
            }
        }
    }
}
