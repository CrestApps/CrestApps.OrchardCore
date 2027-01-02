namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// Where a change order stands.
/// </summary>
public enum ChangeOrderStatus
{
    /// <summary>Being written.</summary>
    Draft,

    /// <summary>Waiting for approval.</summary>
    Submitted,

    /// <summary>Approved; its budget line is added next.</summary>
    Approved,

    /// <summary>Rejected.</summary>
    Rejected,

    /// <summary>Its budget line is on the project.</summary>
    Applied,
}
