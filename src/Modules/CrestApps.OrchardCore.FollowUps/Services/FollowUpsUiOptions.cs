namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// What the Follow-ups pages can offer, set by the features that are on.
/// </summary>
public sealed class FollowUpsUiOptions
{
    /// <summary>
    /// Gets or sets whether the Business Hours feature is on, so a send window can use a business hours schedule.
    /// </summary>
    public bool BusinessHoursEnabled { get; set; }
}
