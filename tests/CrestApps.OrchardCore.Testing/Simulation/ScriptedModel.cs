using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// A chat model without a model: an OpenAI-compatible address on this machine that answers each request from a script and
/// keeps what the site sent, so a test can chat with an assistant and check which tools and agents it was offered.
/// </summary>
public sealed class ScriptedModel : IAsyncDisposable
{
    /// <summary>
    /// The name of the model.
    /// </summary>
    public const string ModelName = "scripted-chat";

    /// <summary>
    /// The exact id the model answers with.
    /// </summary>
    public const string AnswersAs = "scripted-chat-2026-01-01";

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

            var answer = script(request);

            if (answer.StatusCode is { } status)
            {
                context.Response.StatusCode = status;

                if (answer.RetryAfter is { } seconds)
                {
                    context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                }

                return;
            }

            await WriteAsync(context, request, answer);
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

    /// <summary>
    /// Creates the recipe steps that make this model the one a site chats with. The site needs the features of AI, its
    /// connections and OpenAI.
    /// </summary>
    /// <returns>The steps.</returns>
    public JsonArray CreateRecipeSteps()
        =>
        [
            new JsonObject
            {
                ["name"] = "AIProviderConnections",
                ["Connections"] = new JsonArray(new JsonObject
                {
                    ["Source"] = "OpenAI",
                    ["Name"] = "scripted",
                    ["DisplayText"] = "Scripted model",
                    ["Properties"] = new JsonObject
                    {
                        ["OpenAIConnectionMetadata"] = new JsonObject { [nameof(Endpoint)] = Endpoint.ToString(), ["ApiKey"] = "not-a-key" },
                    },
                }),
            },
            new JsonObject
            {
                ["name"] = "AIDeployment",
                ["Deployments"] = new JsonArray(new JsonObject
                {
                    ["Name"] = ModelName,
                    ["ModelName"] = ModelName,
                    ["ClientName"] = "OpenAI",
                    ["ConnectionName"] = "scripted",
                    ["Properties"] = new JsonObject
                    {
                        ["AIDeploymentMetadata"] = new JsonObject { ["Features"] = new JsonArray("textGeneration", "toolCalling", "streaming") },
                    },
                }),
            },
            new JsonObject
            {
                ["name"] = "Settings",
                ["DefaultAIDeploymentSettings"] = new JsonObject
                {
                    ["DefaultChatDeploymentName"] = ModelName,
                    ["DefaultUtilityDeploymentName"] = ModelName,
                },
            },
        ];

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
            var reply = CreateReply("chat.completion", answer, new JsonObject
            {
                ["index"] = 0,
                ["message"] = message,
                ["finish_reason"] = finish,
            });
            reply["usage"] = CountTokens(request, message);
            await context.Response.WriteAsJsonAsync(reply, context.RequestAborted);

            return;
        }

        context.Response.ContentType = "text/event-stream";

        // Azure begins with an event about the request, which names no model.
        var first = CreateReply("", answer, choice: null);
        first["model"] = "";
        await context.Response.WriteAsync($"data: {first.ToJsonString()}\n\n", context.RequestAborted);

        await WriteEventAsync(new JsonObject { ["index"] = 0, ["delta"] = message, ["finish_reason"] = null });
        await WriteEventAsync(new JsonObject { ["index"] = 0, ["delta"] = new JsonObject(), ["finish_reason"] = finish });

        if (request["stream_options"]?["include_usage"]?.GetValue<bool>() == true)
        {
            var usage = CreateReply("chat.completion.chunk", answer, choice: null);
            usage["usage"] = CountTokens(request, message);
            await context.Response.WriteAsync($"data: {usage.ToJsonString()}\n\n", context.RequestAborted);
        }

        await context.Response.WriteAsync("data: [DONE]\n\n", context.RequestAborted);

        Task WriteEventAsync(JsonObject choice)
            => context.Response.WriteAsync($"data: {CreateReply("chat.completion.chunk", answer, choice).ToJsonString()}\n\n", context.RequestAborted);
    }

    private static JsonObject CreateReply(string kind, ScriptedAnswer answer, JsonObject choice)
        => new()
        {
            ["id"] = "chatcmpl-scripted",
            ["object"] = kind,
            ["created"] = 1_765_000_000,
            ["model"] = answer.Model ?? AnswersAs,
            ["choices"] = choice is null ? [] : new JsonArray(choice),
        };

    // Near what a real model would count: four characters a token.
    private static JsonObject CountTokens(JsonObject request, JsonObject answer)
    {
        var (input, output) = (request.ToJsonString().Length / 4, answer.ToJsonString().Length / 4);

        return new JsonObject { ["prompt_tokens"] = input, ["completion_tokens"] = output, ["total_tokens"] = input + output };
    }
}
