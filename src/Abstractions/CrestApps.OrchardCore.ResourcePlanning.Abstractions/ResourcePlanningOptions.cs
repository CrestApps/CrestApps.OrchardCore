namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// The registered work item sources.
/// </summary>
public sealed class ResourcePlanningOptions
{
    /// <summary>
    /// Gets the source of each kind of work, by kind.
    /// </summary>
    public Dictionary<string, Type> WorkItemSources { get; } = new(StringComparer.Ordinal);
}
