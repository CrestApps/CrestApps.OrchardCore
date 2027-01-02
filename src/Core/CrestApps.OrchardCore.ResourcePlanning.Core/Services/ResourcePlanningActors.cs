namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Who changes allocations when no person does.
/// </summary>
public static class ResourcePlanningActors
{
    /// <summary>
    /// The site itself, such as when cancelled work releases its allocations.
    /// </summary>
    public const string System = "System";
}
