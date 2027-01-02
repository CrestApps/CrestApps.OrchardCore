namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// The health of a project, as its manager rates it.
/// </summary>
public enum ProjectHealth
{
    /// <summary>On track.</summary>
    Green,

    /// <summary>At risk.</summary>
    Amber,

    /// <summary>In trouble.</summary>
    Red,
}
