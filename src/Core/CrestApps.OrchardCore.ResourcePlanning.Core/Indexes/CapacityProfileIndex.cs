using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;

/// <summary>
/// Maps a capacity profile to its staff member, so a person's profile is found in one seek.
/// </summary>
public sealed class CapacityProfileIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets where the person's working time comes from.</summary>
    public string Source { get; set; }
}
