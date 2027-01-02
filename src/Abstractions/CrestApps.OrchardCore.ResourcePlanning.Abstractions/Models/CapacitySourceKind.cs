namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// Where a person's working time comes from.
/// </summary>
public enum CapacitySourceKind
{
    /// <summary>Their published Workforce shifts when they have any in the period, else their contract.</summary>
    Automatic,

    /// <summary>Their contract: minutes per work day, or minutes per week over the work days.</summary>
    Contract,

    /// <summary>The weekly shift pattern of the profile.</summary>
    ShiftPattern,

    /// <summary>Their published Workforce shifts only.</summary>
    WorkforceShifts,
}
