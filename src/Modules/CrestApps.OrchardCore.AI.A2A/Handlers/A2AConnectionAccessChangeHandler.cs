using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.AccessChanges;

namespace CrestApps.OrchardCore.AI.A2A.Handlers;

/// <summary>
/// Records changes to who may use an A2A connection's agents.
/// </summary>
internal sealed class A2AConnectionAccessChangeHandler : AIToolAccessChangeHandler<A2AConnection>
{
    public A2AConnectionAccessChangeHandler(AIToolAccessChangeRecorder recorder)
        : base(recorder)
    {
    }

    protected override string ResourceType
        => nameof(AIToolAccessResourceType.A2AConnection);

    protected override string GetName(A2AConnection entry)
        => entry.DisplayText;

    protected override IReadOnlyDictionary<string, AIToolAccessSnapshot> GetSettings(A2AConnection entry)
    {
        var settings = new Dictionary<string, AIToolAccessSnapshot>(StringComparer.Ordinal);
        var resource = new AIToolAccessResource(AIToolAccessResourceType.A2AConnection, entry.ItemId, entry.DisplayText);

        AIToolAccessSnapshots.Add(settings, AIToolAccessSnapshots.Rule, AIToolAccessSnapshots.ForConnection(entry.TryGet<A2AConnectionAccessMetadata>(out var rule) ? rule : null, resource));

        return settings;
    }
}
