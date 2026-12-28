using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Mcp.Drivers;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Records changes to who may use an MCP connection and each of its tools, and to the remote tools accepted.
/// </summary>
internal sealed class McpConnectionAccessChangeHandler : AIToolAccessChangeHandler<McpConnection>
{
    public const string AcceptedTools = "accepted tools";

    public const string ToolPrefix = "tools/";

    public McpConnectionAccessChangeHandler(AIToolAccessChangeRecorder recorder)
        : base(recorder)
    {
    }

    protected override string ResourceType
        => nameof(AIToolAccessResourceType.McpConnection);

    protected override string GetName(McpConnection entry)
        => entry.DisplayText;

    protected override IReadOnlyDictionary<string, AIToolAccessSnapshot> GetSettings(McpConnection entry)
        => GetConnectionSettings(entry);

    internal static Dictionary<string, AIToolAccessSnapshot> GetConnectionSettings(McpConnection entry)
    {
        var settings = new Dictionary<string, AIToolAccessSnapshot>(StringComparer.Ordinal);
        var resource = new AIToolAccessResource(AIToolAccessResourceType.McpConnection, entry.ItemId, entry.DisplayText);
        entry.TryGet<McpConnectionAccessMetadata>(out var access);

        AIToolAccessSnapshots.Add(settings, AIToolAccessSnapshots.Rule, AIToolAccessSnapshots.ForConnection(access, resource));

        var connectionLevel = McpConnectionAccessDisplayDriver.GetToolLevel(access ?? new McpConnectionAccessMetadata(), null, resource);

        foreach (var (name, tool) in access?.Tools ?? [])
        {
            if (string.IsNullOrEmpty(name) || tool is null)
            {
                continue;
            }

            settings[ToolPrefix + name] = new AIToolAccessSnapshot(
                AIToolAccessChangeRecorder.ToJson(tool),
                McpConnectionAccessDisplayDriver.GetToolLevel(access, tool, resource),
                connectionLevel);
        }

        if (entry.TryGet<McpConnectionToolPins>(out var pins))
        {
            AIToolAccessSnapshots.Add(settings, AcceptedTools, AIToolAccessSnapshots.ForEntries(new SortedDictionary<string, string>(pins.Tools ?? [], StringComparer.Ordinal)));
        }

        return settings;
    }
}

/// <summary>
/// Records changes to which MCP server clients may use a prompt.
/// </summary>
internal sealed class McpPromptAccessChangeHandler : AIToolAccessChangeHandler<McpPrompt>
{
    public McpPromptAccessChangeHandler(AIToolAccessChangeRecorder recorder)
        : base(recorder)
    {
    }

    protected override string ResourceType
        => nameof(AIToolAccessResourceType.McpPrompt);

    protected override string GetName(McpPrompt entry)
        => entry.Prompt?.Name ?? entry.Name;

    protected override IReadOnlyDictionary<string, AIToolAccessSnapshot> GetSettings(McpPrompt entry)
    {
        var settings = new Dictionary<string, AIToolAccessSnapshot>(StringComparer.Ordinal);
        var resource = new AIToolAccessResource(AIToolAccessResourceType.McpPrompt, entry.ItemId, GetName(entry) ?? entry.ItemId);

        AIToolAccessSnapshots.Add(settings, AIToolAccessSnapshots.Rule, AIToolAccessSnapshots.ForCallers(entry.TryGet<McpCapabilityAccessMetadata>(out var rule) ? rule : null, resource));

        return settings;
    }
}

/// <summary>
/// Records changes to which MCP server clients may list and read a resource.
/// </summary>
internal sealed class McpResourceAccessChangeHandler : AIToolAccessChangeHandler<McpResource>
{
    public McpResourceAccessChangeHandler(AIToolAccessChangeRecorder recorder)
        : base(recorder)
    {
    }

    protected override string ResourceType
        => nameof(AIToolAccessResourceType.McpResource);

    protected override string GetName(McpResource entry)
        => entry.Resource?.Name ?? entry.DisplayText;

    protected override IReadOnlyDictionary<string, AIToolAccessSnapshot> GetSettings(McpResource entry)
    {
        var settings = new Dictionary<string, AIToolAccessSnapshot>(StringComparer.Ordinal);
        var resource = new AIToolAccessResource(AIToolAccessResourceType.McpResource, entry.ItemId, GetName(entry) ?? entry.ItemId);

        AIToolAccessSnapshots.Add(settings, AIToolAccessSnapshots.Rule, AIToolAccessSnapshots.ForCallers(entry.TryGet<McpCapabilityAccessMetadata>(out var rule) ? rule : null, resource));

        return settings;
    }
}
