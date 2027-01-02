namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// The demand of a work role nobody fills yet: role demands of the work item sources and bookings of the role.
/// </summary>
public sealed class BoardRoleRow
{
    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the minutes needed in each column.</summary>
    public IReadOnlyList<int> Minutes { get; set; } = [];

    /// <summary>Gets or sets the work that needs the role, to book someone for.</summary>
    public IReadOnlyList<BoardRoleDemand> Demands { get; set; } = [];
}
