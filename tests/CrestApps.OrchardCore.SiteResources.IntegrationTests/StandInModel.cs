using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// Answers as an OpenAI-compatible model does, with the tool calls a test wants, so a whole chat turn runs as on a real site:
/// the hub, the provider, the access rules of the tools and the tools themselves.
/// </summary>
internal sealed class StandInModel : IAsyncDisposable
{
    private readonly WebApplication _application;
    private readonly ConcurrentDictionary<string, string> _results = new();

    private readonly ConcurrentQueue<(string Tool, string Arguments)> _nextCalls = new();

    private readonly ConcurrentQueue<(string Instructions, string[] Tools)> _requests = new();

    private StandInModel(WebApplication application)
    {
        _application = application;
    }

    /// <summary>
    /// Gets the address to give an OpenAI connection.
    /// </summary>
    public Uri Endpoint { get; private set; }

    public static async Task<StandInModel> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        var model = new StandInModel(builder.Build());
        model._application.Map("/{**path}", model.AnswerAsync);
        await model._application.StartAsync();

        model.Endpoint = new Uri(model._application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>().Addresses.First() + "/v1");

        return model;
    }

    /// <summary>
    /// Makes the model call this tool in the next turn that offers it.
    /// </summary>
    public void Call(string tool, JsonObject arguments)
    {
        _nextCalls.Clear();
        ThenCall(tool, arguments);
    }

    /// <summary>
    /// Makes the model call this tool after the calls before it, such as a tool of the agent it hands a job to.
    /// </summary>
    public void ThenCall(string tool, JsonObject arguments)
    {
        _results.TryRemove(tool, out _);
        _nextCalls.Enqueue((tool, arguments.ToJsonString()));
    }

    /// <summary>
    /// Gets what the site told the model about its call.
    /// </summary>
    public string GetResult(string tool)
        => _results.TryGetValue(tool, out var result) ? result : null;

    /// <summary>
    /// Gets the system message and the names of the tools of each request, in the order they came.
    /// </summary>
    public IReadOnlyList<(string Instructions, string[] Tools)> Requests
        => [.. _requests];

    public ValueTask DisposeAsync()
        => _application.DisposeAsync();

    private async Task AnswerAsync(HttpContext context)
    {
        var request = (await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted)).AsObject();
        var messages = request["messages"]?.AsArray() ?? [];

        // The result of a call comes back with the ID of the call, which is the name of its tool here.
        foreach (var message in messages.Where(message => message["role"]?.ToString() == "tool"))
        {
            _results[message["tool_call_id"].ToString().Split(':')[0]] = message["content"]?.ToString();
        }

        JsonObject delta;
        var finish = "stop";
        var offered = request["tools"]?.AsArray().Select(tool => tool["function"]?["name"]?.ToString()).ToArray() ?? [];

        _requests.Enqueue((string.Join('\n', messages.Where(message => message["role"]?.ToString() is "system" or "developer").Select(message => message["content"]?.ToString())), offered));

        if (_nextCalls.TryPeek(out var call) && offered.Contains(call.Tool))
        {
            _nextCalls.TryDequeue(out _);
            finish = "tool_calls";
            delta = new JsonObject
            {
                ["role"] = "assistant",
                ["tool_calls"] = new JsonArray(new JsonObject
                {
                    ["index"] = 0,
                    ["id"] = $"{call.Tool}:{Guid.NewGuid():N}",
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = call.Tool, ["arguments"] = call.Arguments },
                }),
            };
        }
        else
        {
            delta = new JsonObject { ["role"] = "assistant", ["content"] = "Done." };
        }

        var isStream = request["stream"]?.GetValue<bool>() == true;
        var answer = new JsonObject
        {
            ["id"] = "answer",
            ["object"] = isStream ? "chat.completion.chunk" : "chat.completion",
            ["created"] = 1,
            ["model"] = "stand-in",
            ["choices"] = new JsonArray(new JsonObject
            {
                ["index"] = 0,
                [isStream ? "delta" : "message"] = delta,
                ["finish_reason"] = finish,
            }),
        };

        if (!isStream)
        {
            await context.Response.WriteAsJsonAsync(answer, JsonSerializerOptions.Web, context.RequestAborted);

            return;
        }

        context.Response.ContentType = "text/event-stream";
        await context.Response.WriteAsync($"data: {answer.ToJsonString()}\n\ndata: [DONE]\n\n", context.RequestAborted);
    }
}
