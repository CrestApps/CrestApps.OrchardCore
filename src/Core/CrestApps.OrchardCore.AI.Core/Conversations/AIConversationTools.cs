using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Core.Telemetry;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// Puts the tools a conversation's profile is configured with in front of a completion that does not go through
/// the orchestrator, together with the system tools the channel adds.
/// </summary>
/// <remarks>
/// Automated SMS and turn-based phone conversations call the completion service directly. The function-invocation
/// handler only offers the tools in the context's scoped entries, which the orchestrator normally fills, so without
/// this the model saw no tools but the channel's own. The profile's tools, tool instances, MCP connections and
/// agents now come from the same registry the orchestrator reads, and the channel's system tools are added after
/// them.
/// </remarks>
public static class AIConversationTools
{
    /// <summary>
    /// Sets the completion's tools: the profile's tools from the registry plus <paramref name="systemTools"/>.
    /// </summary>
    /// <param name="toolRegistry">The tool registry.</param>
    /// <param name="context">The completion context built for the profile.</param>
    /// <param name="systemTools">The channel's system tools, such as ending a call or transferring it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries offered to the model.</returns>
    public static async Task<IReadOnlyList<ToolRegistryEntry>> AttachAsync(
        IToolRegistry toolRegistry,
        AICompletionContext context,
        IEnumerable<ToolRegistryEntry> systemTools,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var entries = new List<ToolRegistryEntry>();

        if (toolRegistry is not null && !context.DisableTools)
        {
            entries.AddRange(await toolRegistry.GetAllAsync(context, cancellationToken) ?? []);
        }

        foreach (var systemTool in systemTools ?? [])
        {
            if (systemTool is not null && !entries.Exists(entry => string.Equals(entry.Name, systemTool.Name, StringComparison.Ordinal)))
            {
                entries.Add(systemTool);
            }
        }

        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = entries;

        return entries;
    }

    /// <summary>
    /// Sets the completion's tools for a conversation anyone may start, such as a text message or a messaging channel:
    /// the profile's tools that a caller who is not signed in may call, plus <paramref name="systemTools"/>. A tool is
    /// kept when <paramref name="accessGate"/> offers it to a visitor: a tool marked safe for anonymous callers, one whose
    /// permission the Anonymous role holds, or one whose policy decides for visitors. Tool instances, MCP tools and agents
    /// follow their own rules the same way. The system tools are held to the same check. Without a gate nothing is offered.
    /// </summary>
    /// <param name="toolRegistry">The tool registry.</param>
    /// <param name="accessGate">The access gate, asked for a visitor.</param>
    /// <param name="context">The completion context built for the profile.</param>
    /// <param name="systemTools">The channel's system tools, such as transferring to a live agent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries offered to the model.</returns>
    public static async Task<IReadOnlyList<ToolRegistryEntry>> AttachForVisitorAsync(
        IToolRegistry toolRegistry,
        IAIToolAccessGate accessGate,
        AICompletionContext context,
        IEnumerable<ToolRegistryEntry> systemTools,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var entries = new List<ToolRegistryEntry>();

        if (accessGate is null)
        {
            context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = entries;

            return entries;
        }

        if (toolRegistry is not null && !context.DisableTools)
        {
            foreach (var entry in await toolRegistry.GetAllAsync(context, cancellationToken) ?? [])
            {
                if (await IsOfferedToVisitorAsync(accessGate, entry, cancellationToken))
                {
                    entries.Add(entry);
                }
            }
        }

        foreach (var systemTool in systemTools ?? [])
        {
            if (!entries.Exists(entry => string.Equals(entry.Name, systemTool?.Name, StringComparison.Ordinal)) &&
                await IsOfferedToVisitorAsync(accessGate, systemTool, cancellationToken))
            {
                entries.Add(systemTool);
            }
        }

        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = entries;

        return entries;
    }

    public static readonly TimeSpan DefaultCallToolTimeout = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Puts a time limit on every tool the completion offers but the channel's system tools, which only record a
    /// decision and return at once.
    /// </summary>
    /// <param name="context">The completion context whose tools <see cref="AttachAsync"/> set.</param>
    /// <param name="timeout">The limit for tools that do not set their own.</param>
    /// <param name="started">Called with a tool's name when it starts running.</param>
    /// <param name="finished">Called with a tool's name when it stops running.</param>
    /// <returns>The entries now offered to the model.</returns>
    public static IReadOnlyList<ToolRegistryEntry> LimitRunTime(
        AICompletionContext context,
        TimeSpan timeout,
        Action<string> started = null,
        Action<string> finished = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!context.AdditionalProperties.TryGetValue(FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey, out var value) ||
            value is not IEnumerable<ToolRegistryEntry> current)
        {
            return [];
        }

        // Copies, never the registry's own entries: a registry may hand the same instances to every request.
        var limited = current
            .Where(entry => entry is not null)
            .Select(entry => entry.Source == ToolRegistryEntrySource.System || entry.CreateAsync is null
                ? entry
                : Limit(entry, timeout, started, finished))
            .ToList();

        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = limited;

        return limited;
    }

    /// <summary>
    /// Reports what every tool the completion offers was asked and returned, whatever the provider's response shows of it.
    /// A tool that throws is not reported. One that returns its error as a result is: it may have done part of its work.
    /// </summary>
    /// <param name="context">The completion context whose tools <see cref="AttachAsync"/> set.</param>
    /// <param name="ran">Called when a tool has run. Tools may run side by side.</param>
    public static void RecordRuns(AICompletionContext context, Action<AIToolRun> ran)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(ran);

        if (!context.AdditionalProperties.TryGetValue(FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey, out var value) ||
            value is not IEnumerable<ToolRegistryEntry> current)
        {
            return;
        }

        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = current
            .Where(entry => entry is not null)
            .Select(entry => entry.CreateAsync is null
                ? entry
                : Wrap(entry, function => new RecordedAIFunction(function, ran)))
            .ToList();
    }

    /// <summary>
    /// Answers the calls a reply already made from what its tools returned then, for a reply that is asked for again. A
    /// tool called with the arguments of an earlier run returns that run's result without running. Called with other
    /// arguments, a tool that only reads (<see cref="AIToolKind.Read"/>) runs, because the reply may need something the
    /// first attempt did not look up. Any other tool that already ran returns what it returned before, so nothing is
    /// booked, sent or changed twice.
    /// </summary>
    /// <param name="context">The completion context whose tools <see cref="AttachAsync"/> set.</param>
    /// <param name="runs">What the tools were asked and returned, as <see cref="RecordRuns"/> reported it.</param>
    public static void Replay(AICompletionContext context, IEnumerable<AIToolRun> runs)
    {
        ArgumentNullException.ThrowIfNull(context);

        var earlier = (runs ?? [])
            .Where(run => !string.IsNullOrEmpty(run?.Name))
            .ToLookup(run => run.Name, StringComparer.OrdinalIgnoreCase);

        if (earlier.Count == 0 ||
            !context.AdditionalProperties.TryGetValue(FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey, out var value) ||
            value is not IEnumerable<ToolRegistryEntry> current)
        {
            return;
        }

        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = current
            .Where(entry => entry is not null)
            .Select(entry => entry.CreateAsync is null || !earlier.Contains(entry.Name ?? string.Empty)
                ? entry
                : Wrap(entry, function => new ReplayedAIFunction(function, [.. earlier[entry.Name]], entry.Kind == AIToolKind.Read)))
            .ToList();
    }

    /// <summary>
    /// Replaces the named tools the completion offers with ones that return a fixed result instead of running, for
    /// simulation tests.
    /// </summary>
    /// <param name="context">The completion context whose tools <see cref="AttachAsync"/> set.</param>
    /// <param name="mockedTools">The result each tool returns, by tool name.</param>
    public static void Mock(AICompletionContext context, IReadOnlyDictionary<string, string> mockedTools)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (mockedTools is not { Count: > 0 } ||
            !context.AdditionalProperties.TryGetValue(FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey, out var value) ||
            value is not IEnumerable<ToolRegistryEntry> current)
        {
            return;
        }

        var mocks = new Dictionary<string, string>(mockedTools, StringComparer.OrdinalIgnoreCase);

        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = current
            .Where(entry => entry is not null)
            .Select(entry => entry.CreateAsync is null || !mocks.TryGetValue(entry.Name ?? string.Empty, out var result)
                ? entry
                : Wrap(entry, function => new MockedAIFunction(function, result)))
            .ToList();
    }

    /// <summary>
    /// Creates a registry entry for a system tool registered as a keyed <see cref="AITool"/>. The entry carries the rule,
    /// kind and approval the tool's registration declares, so the access gate decides about it like about any other tool.
    /// </summary>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <param name="toolName">The tool's registered name.</param>
    /// <param name="description">What the tool does.</param>
    /// <returns>The entry, or <see langword="null"/> when no tool is registered with that name.</returns>
    public static ToolRegistryEntry SystemTool(AIToolDefinitionOptions toolDefinitions, string toolName, string description)
    {
        ArgumentNullException.ThrowIfNull(toolDefinitions);
        ArgumentException.ThrowIfNullOrEmpty(toolName);

        if (!toolDefinitions.TryGetTool(toolName, out var definition))
        {
            return null;
        }

        return new ToolRegistryEntry
        {
            Id = toolName,
            Name = toolName,
            Description = description,
            Source = ToolRegistryEntrySource.System,
            RequiresApproval = definition.RequiresApproval,
            ApprovalFloor = definition.RequiresApprovalExplicit == true ? ToolApprovalMode.EveryCall : null,
            Kind = definition.Kind,
            AccessSubject = AIToolAccessSubject.ForDefinition(definition),
            CreateAsync = serviceProvider => ValueTask.FromResult(serviceProvider.GetKeyedService<AITool>(toolName)),
        };
    }

    private static async ValueTask<bool> IsOfferedToVisitorAsync(IAIToolAccessGate accessGate, ToolRegistryEntry entry, CancellationToken cancellationToken)
        => entry is not null &&
            !string.IsNullOrEmpty(entry.Name) &&
            entry.AccessSubject is not null &&
            await accessGate.CanOfferAsync(entry.AccessSubject, AIToolCaller.Visitor, cancellationToken);

    private static ToolRegistryEntry Limit(ToolRegistryEntry entry, TimeSpan timeout, Action<string> started, Action<string> finished)
        => Wrap(entry, function => function is TimeLimitedAIFunction
            ? function
            : new TimeLimitedAIFunction(function, timeout, started, finished)
            {
                ToolSource = AIModuleTelemetry.GetToolSource(entry.Source),
            });

    // A copy, never the registry's own entry: a registry may hand the same instance to every request. It keeps every
    // property, because CrestApps.Core reads the approval ones to decide whether the tool may run at all.
    private static ToolRegistryEntry Wrap(ToolRegistryEntry entry, Func<AIFunction, AIFunction> wrap)
    {
        var create = entry.CreateAsync;

        return entry.Copy(async serviceProvider =>
        {
            var tool = await create(serviceProvider);

            return tool is AIFunction function ? wrap(function) : tool;
        });
    }
}
