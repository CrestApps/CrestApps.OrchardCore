using System.Text.Json;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// Completes the way CrestApps.Core's named completion clients do: the tools the caller attached run through the real
/// <see cref="FunctionInvokingChatClient"/>, so the response holds the messages of every round. Behind it, a model that
/// calls one of those tools and then answers.
/// </summary>
internal sealed class ToolCallingCompletion
{
    /// <summary>
    /// Gets the name of the tool the model calls. The completion fails when the caller did not offer it.
    /// </summary>
    public required string ToolName { get; init; }

    /// <summary>
    /// Gets the text the model writes beside its tool call, or <see langword="null"/> for a call with no text.
    /// </summary>
    public string Remark { get; init; }

    /// <summary>
    /// Gets the name of a tool the model calls in a round before <see cref="ToolName"/>, or <see langword="null"/> for
    /// none.
    /// </summary>
    public string FirstToolName { get; init; }

    /// <summary>
    /// Gets the text the model writes beside its call to <see cref="FirstToolName"/>.
    /// </summary>
    public string FirstRemark { get; init; }

    /// <summary>
    /// Gets the text the model writes once it has the tool's result.
    /// </summary>
    public string Answer { get; init; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the provider fails once it has the tool's result, so the model never answers.
    /// </summary>
    public bool FailsAfterTheTool { get; init; }

    /// <summary>
    /// Gets what the tools returned to the model, in order.
    /// </summary>
    public List<string> ToolResults { get; } = [];

    /// <summary>
    /// Completes with the tools attached to <paramref name="context"/>.
    /// </summary>
    /// <param name="context">The completion context, with the tools the caller attached.</param>
    /// <param name="messages">The conversation.</param>
    /// <param name="services">The services the tools are created with and run with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages of every round.</returns>
    public async Task<ChatResponse> CompleteAsync(
        AICompletionContext context,
        IEnumerable<ChatMessage> messages,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var options = new ChatOptions { Tools = [] };

        if (!context.DisableTools &&
            context.AdditionalProperties.TryGetValue(FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey, out var value))
        {
            foreach (var entry in Assert.IsType<IEnumerable<ToolRegistryEntry>>(value, exactMatch: false))
            {
                // A system tool the test registers no implementation for is not offered.
                if (await entry.CreateAsync(services) is { } tool)
                {
                    options.Tools.Add(tool);
                }
            }
        }

        Assert.Contains(ToolName, options.Tools.Select(tool => tool.Name));

        using var client = new FunctionInvokingChatClient(new Model(this), functionInvocationServices: services);

        return await client.GetResponseAsync(messages, options, cancellationToken);
    }

    private sealed class Model(ToolCallingCompletion completion) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions options = null, CancellationToken cancellationToken = default)
        {
            var results = messages.Count(message => message.Role == ChatRole.Tool);

            completion.ToolResults.Clear();
            completion.ToolResults.AddRange(messages
                .SelectMany(message => message.Contents.OfType<FunctionResultContent>())
                .Select(content => content.Result?.ToString()));

            if (completion.FirstToolName is not null)
            {
                if (results == 0)
                {
                    return Task.FromResult(Call("call-0", completion.FirstToolName, completion.FirstRemark));
                }

                results--;
            }

            if (results > 0 && completion.FailsAfterTheTool)
            {
                throw new InvalidOperationException("The provider failed.");
            }

            return Task.FromResult(results == 0
                ? Call("call-1", completion.ToolName, completion.Remark)
                : new ChatResponse(new ChatMessage(ChatRole.Assistant, completion.Answer)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Automated replies do not stream.");

        public object GetService(Type serviceType, object serviceKey = null) => null;

        public void Dispose()
        {
        }

        private static ChatResponse Call(string callId, string toolName, string remark)
        {
            List<AIContent> contents = [new FunctionCallContent(callId, toolName, new Dictionary<string, object>())];

            if (remark is not null)
            {
                contents.Insert(0, new TextContent(remark));
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, contents));
        }
    }
}

/// <summary>
/// A tool a profile offers, which counts how often it ran.
/// </summary>
internal sealed class LookupTool : AIFunction
{
    /// <summary>
    /// The name the model calls the tool by.
    /// </summary>
    public const string ToolName = "lookupPrice";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>("""{ "type": "object", "properties": {} }""");

    /// <summary>
    /// Gets how often the tool ran.
    /// </summary>
    public int Runs { get; private set; }

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <summary>
    /// Describes the tool as the registry does for a profile that selects it: one that a customer may call.
    /// </summary>
    /// <returns>The registry entry.</returns>
    public ToolRegistryEntry ToEntry()
        => new()
        {
            Id = ToolName,
            Name = ToolName,
            Source = ToolRegistryEntrySource.Local,
            Kind = AIToolKind.Read,

            // The customer is not signed in, so only a tool marked safe for that is offered to them.
            AccessSubject = AIToolAccessSubject.Create(AIToolAccessSubjectType.CodeTool, ToolName, null, AIToolAccessRule.AnonymousSafe, AIToolKind.Read),
            CreateAsync = _ => ValueTask.FromResult<AITool>(this),
        };

    /// <inheritdoc/>
    protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        Runs++;

        return ValueTask.FromResult<object>("$42");
    }
}
