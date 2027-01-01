using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.PlaywrightTests.AI;

/// <summary>
/// A chat model without a model: an OpenAI-compatible address on this machine that answers each request from a script and
/// keeps what the site sent, so a journey can chat with an assistant and check which tools and agents it was offered.
/// </summary>
internal sealed class ScriptedModel : IAsyncDisposable
{
    private readonly WebApplication _application;
    private readonly ConcurrentQueue<JsonObject> _requests = new();

    private ScriptedModel(WebApplication application)
    {
        _application = application;
    }

    /// <summary>
    /// Gets the base address to give an OpenAI connection.
    /// </summary>
    public Uri Endpoint { get; private set; }

    /// <summary>
    /// Gets the chat completion requests the site sent, in order.
    /// </summary>
    public IReadOnlyList<JsonObject> Requests => [.. _requests];

    /// <summary>
    /// Starts the model.
    /// </summary>
    /// <param name="script">Answers a chat completion request.</param>
    /// <returns>The model.</returns>
    public static async Task<ScriptedModel> StartAsync(Func<JsonObject, ScriptedAnswer> script)
    {
        ArgumentNullException.ThrowIfNull(script);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        var application = builder.Build();
        var model = new ScriptedModel(application);

        application.MapPost("/v1/chat/completions", async context =>
        {
            var request = (await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted)).AsObject();

            model._requests.Enqueue(request);

            await WriteAsync(context, request, script(request));
        });

        await application.StartAsync();

        model.Endpoint = new Uri(new Uri(application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>().Addresses.First()), "/v1");

        return model;
    }

    /// <summary>
    /// Gets the names of the tools and agents a request offers the model.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The names.</returns>
    public static string[] GetToolNames(JsonObject request)
        => [.. (request["tools"]?.AsArray() ?? []).Select(tool => tool["function"]["name"].GetValue<string>())];

    /// <summary>
    /// Gets the role of the last message of a request: <c>user</c> for a new question, <c>tool</c> for a tool's result.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The role.</returns>
    public static string GetLastRole(JsonObject request)
        => request["messages"].AsArray().Last()["role"].GetValue<string>();

    /// <summary>
    /// Gets the text of the last message of a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The text.</returns>
    public static string GetLastText(JsonObject request)
        => GetText(request["messages"].AsArray().Last());

    /// <summary>
    /// Gets the instructions a request starts with.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The text of its system messages.</returns>
    public static string GetInstructions(JsonObject request)
        => string.Join('\n', request["messages"].AsArray().Where(message => message["role"].GetValue<string>() == "system").Select(GetText));

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => _application.DisposeAsync();

    private static string GetText(JsonNode message)
        => message["content"] switch
        {
            JsonArray parts => string.Concat(parts.Select(part => part["text"]?.GetValue<string>())),
            JsonValue text => text.GetValue<string>(),
            _ => null,
        };

    private static async Task WriteAsync(HttpContext context, JsonObject request, ScriptedAnswer answer)
    {
        var message = new JsonObject { ["role"] = "assistant", ["content"] = answer.Text };

        if (answer.ToolName is not null)
        {
            message["tool_calls"] = new JsonArray(new JsonObject
            {
                ["index"] = 0,
                ["id"] = "call_" + Guid.NewGuid().ToString("n"),
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = answer.ToolName,
                    ["arguments"] = (answer.Arguments ?? []).ToJsonString(),
                },
            });
        }

        var finish = answer.ToolName is null ? "stop" : "tool_calls";

        if (request["stream"]?.GetValue<bool>() != true)
        {
            await context.Response.WriteAsJsonAsync(CreateReply("chat.completion", request, new JsonObject
            {
                ["index"] = 0,
                ["message"] = message,
                ["finish_reason"] = finish,
            }), context.RequestAborted);

            return;
        }

        context.Response.ContentType = "text/event-stream";

        await WriteEventAsync(new JsonObject { ["index"] = 0, ["delta"] = message, ["finish_reason"] = null });
        await WriteEventAsync(new JsonObject { ["index"] = 0, ["delta"] = new JsonObject(), ["finish_reason"] = finish });
        await context.Response.WriteAsync("data: [DONE]\n\n", context.RequestAborted);

        Task WriteEventAsync(JsonObject choice)
            => context.Response.WriteAsync($"data: {CreateReply("chat.completion.chunk", request, choice).ToJsonString()}\n\n", context.RequestAborted);
    }

    private static JsonObject CreateReply(string kind, JsonObject request, JsonObject choice)
        => new()
        {
            ["id"] = "chatcmpl-scripted",
            ["object"] = kind,
            ["created"] = 1_765_000_000,
            ["model"] = request["model"]?.DeepClone(),
            ["choices"] = new JsonArray(choice),
        };
}

/// <summary>
/// What a <see cref="ScriptedModel"/> answers: text, or a call of one of the tools or agents it was offered.
/// </summary>
/// <param name="Text">The text, or <see langword="null"/> for a tool call.</param>
/// <param name="ToolName">The tool or agent to call, or <see langword="null"/> for text.</param>
/// <param name="Arguments">The arguments of the call.</param>
internal sealed record ScriptedAnswer(string Text, string ToolName = null, JsonObject Arguments = null);
