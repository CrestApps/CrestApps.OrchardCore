using CrestApps.Core;
using CrestApps.Core.AI.Tooling;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Records changes to who may use a tool instance.
/// </summary>
public sealed class AIToolInstanceAccessChangeHandler : AIToolAccessChangeHandler<AIToolInstance>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolInstanceAccessChangeHandler"/> class.
    /// </summary>
    /// <param name="recorder">The recorder.</param>
    public AIToolInstanceAccessChangeHandler(AIToolAccessChangeRecorder recorder)
        : base(recorder)
    {
    }

    /// <inheritdoc/>
    protected override string ResourceType
        => nameof(AIToolAccessResourceType.ToolInstance);

    /// <inheritdoc/>
    protected override string GetName(AIToolInstance entry)
        => entry.Name;

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, AIToolAccessSnapshot> GetSettings(AIToolInstance entry)
    {
        var settings = new Dictionary<string, AIToolAccessSnapshot>(StringComparer.Ordinal);
        var resource = new AIToolAccessResource(AIToolAccessResourceType.ToolInstance, entry.ItemId, entry.Name);

        AIToolAccessSnapshots.Add(settings, AIToolAccessSnapshots.Rule, AIToolAccessSnapshots.ForToolInstance(entry.TryGet<AIToolInstanceAccessMetadata>(out var rule) ? rule : null, resource));

        return settings;
    }
}
