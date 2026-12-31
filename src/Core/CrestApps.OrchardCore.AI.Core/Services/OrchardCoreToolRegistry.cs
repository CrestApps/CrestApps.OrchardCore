using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Core.Models;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Orchard Core's <see cref="IToolRegistry"/>. It reads CrestApps.Core's registry and applies
/// <see cref="AIToolApprovalOptions"/> to the tools: one that publishes asks the person in the chat first, and one that
/// can only write to the customer of the conversation does not. Every path that offers tools to a model reads this
/// registry, so a chat, an agent and an automated conversation ask alike. What an agent uses while it runs is counted as
/// the agent's (<see cref="AIAgentUsageScope"/>), not as the usage of the profile that called it.
/// </summary>
public sealed class OrchardCoreToolRegistry : IToolRegistry
{
    private readonly IToolRegistry _registry;
    private readonly AIToolApprovalOptions _options;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardCoreToolRegistry"/> class.
    /// </summary>
    /// <param name="registry">The registry of CrestApps.Core.</param>
    /// <param name="options">Which tools ask, or don't, against their kind.</param>
    /// <param name="services">The services of the turn.</param>
    public OrchardCoreToolRegistry(
        IToolRegistry registry,
        IOptions<AIToolApprovalOptions> options,
        IServiceProvider services)
    {
        _registry = registry;
        _options = options.Value;
        _services = services;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ToolRegistryEntry>> GetAllAsync(AICompletionContext context, CancellationToken cancellationToken = default)
        => await ApplyAsync(await _registry.GetAllAsync(context, cancellationToken));

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ToolRegistryEntry>> SearchAsync(string query, int topK, AICompletionContext context, CancellationToken cancellationToken = default)
        => await ApplyAsync(await _registry.SearchAsync(query, topK, context, cancellationToken));

    private async Task<IReadOnlyList<ToolRegistryEntry>> ApplyAsync(IReadOnlyList<ToolRegistryEntry> entries)
    {
        if (entries is not { Count: > 0 })
        {
            return entries;
        }

        // A service (a workflow, a post-session task, a key) has nobody to ask, and runs only what its role was given.
        var isService = AIToolCallerPrincipal.GetCaller(_services).Trust == AIToolCallerTrust.Service;
        var applied = new List<ToolRegistryEntry>(entries.Count);

        foreach (var entry in entries)
        {
            applied.Add(await ApplyAsync(entry, isService));
        }

        return applied;
    }

    private async ValueTask<ToolRegistryEntry> ApplyAsync(ToolRegistryEntry entry, bool isService)
    {
        if (entry is { Source: ToolRegistryEntrySource.Agent, SourceId.Length: > 0, CreateAsync: not null })
        {
            return entry.Wrap(function => new AgentUsageAIFunction(function, new AIAgentUsage
            {
                ProfileId = entry.SourceId,
                Name = entry.Name,
            }));
        }

        // The options name tools registered in code: a remote tool or a tool instance may have the same name.
        if (entry?.AccessSubject?.Type != AIToolAccessSubjectType.CodeTool)
        {
            return entry;
        }

        if (!entry.RequiresApproval)
        {
            return !isService && _options.AsksFirst(entry.Name)
                ? entry.Copy(requiresApproval: true)
                : entry;
        }

        return entry.ApprovalFloor is null && await _options.RunsWithoutAskingAsync(entry.Name, _services)
            ? entry.Copy(requiresApproval: false)
            : entry;
    }
}
