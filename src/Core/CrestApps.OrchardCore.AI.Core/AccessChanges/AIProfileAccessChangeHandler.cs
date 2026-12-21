using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Records changes to who may use an agent, whether it is always available, and the role a profile's post-session
/// work runs as.
/// </summary>
public sealed class AIProfileAccessChangeHandler : AIToolAccessChangeHandler<AIProfile>
{
    /// <summary>
    /// The name of an agent's availability.
    /// </summary>
    public const string Availability = "availability";

    /// <summary>
    /// The name of the role a profile's post-session work runs as.
    /// </summary>
    public const string PostSessionRole = "post-session role";

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileAccessChangeHandler"/> class.
    /// </summary>
    /// <param name="recorder">The recorder.</param>
    public AIProfileAccessChangeHandler(AIToolAccessChangeRecorder recorder)
        : base(recorder)
    {
    }

    /// <inheritdoc/>
    protected override string ResourceType
        => nameof(AIToolAccessResourceType.AgentProfile);

    /// <inheritdoc/>
    protected override string GetName(AIProfile entry)
        => entry.Name;

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, AIToolAccessSnapshot> GetSettings(AIProfile entry)
    {
        var settings = new Dictionary<string, AIToolAccessSnapshot>(StringComparer.Ordinal);

        if (entry.Type == AIProfileType.Agent)
        {
            var resource = new AIToolAccessResource(AIToolAccessResourceType.AgentProfile, entry.ItemId, entry.Name);

            AIToolAccessSnapshots.Add(settings, AIToolAccessSnapshots.Rule, AIToolAccessSnapshots.ForCallers(entry.TryGet<AIAgentAccessMetadata>(out var rule) ? rule : null, resource));

            if (entry.TryGet<AgentMetadata>(out var agent))
            {
                AIToolAccessSnapshots.Add(settings, Availability, AIToolAccessSnapshots.ForValue(
                    agent.Availability.ToString(),
                    (_, after) => string.Equals(after, AIToolAccessChangeRecorder.ToJson(nameof(AgentAvailability.AlwaysAvailable)), StringComparison.Ordinal)));
            }
        }

        AIToolAccessSnapshots.Add(settings, PostSessionRole, AIToolAccessSnapshots.ForValue(entry.GetSettings<AIServiceIdentitySettings>()?.RoleName));

        return settings;
    }
}
