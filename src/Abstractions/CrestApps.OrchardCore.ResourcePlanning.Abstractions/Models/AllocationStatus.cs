namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// Whether an allocation still books time.
/// </summary>
public enum AllocationStatus
{
    /// <summary>It books time.</summary>
    Active,

    /// <summary>Released: by a person, or because its work was cancelled or done. It books nothing.</summary>
    Released,
}
