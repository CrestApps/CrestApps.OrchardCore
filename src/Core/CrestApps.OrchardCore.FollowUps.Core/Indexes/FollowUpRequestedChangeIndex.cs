using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.FollowUps.Core.Indexes;

/// <summary>
/// The index the changes that still have to be applied to follow-ups are found by.
/// </summary>
public sealed class FollowUpRequestedChangeIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the id of the follow-up to change.
    /// </summary>
    public string FollowUpId { get; set; }

    /// <summary>
    /// Gets or sets when the change was asked for, in UTC.
    /// </summary>
    public DateTime RequestedUtc { get; set; }
}
