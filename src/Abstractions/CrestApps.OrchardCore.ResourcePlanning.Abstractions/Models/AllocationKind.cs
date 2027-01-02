namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// How firmly hours are booked.
/// </summary>
public enum AllocationKind
{
    /// <summary>Tentative: planned, not promised.</summary>
    Soft,

    /// <summary>Confirmed: promised; booking it over a person's capacity needs a reason and a permission.</summary>
    Hard,
}
