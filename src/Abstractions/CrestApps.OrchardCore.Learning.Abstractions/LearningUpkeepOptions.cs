namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// When Learning's hourly upkeep raises its notices. Bound from <c>CrestApps:Learning:Upkeep</c>.
/// </summary>
public sealed class LearningUpkeepOptions
{
    /// <summary>
    /// Gets or sets how many days before access ends the access-ending notice is raised. Zero turns it off.
    /// </summary>
    public int AccessEndingNoticeDays { get; set; } = 7;

    /// <summary>
    /// Gets or sets after how many days without activity a learner counts as inactive. Zero turns it off.
    /// </summary>
    public int InactiveDays { get; set; } = 14;

    /// <summary>
    /// Gets or sets how many days before the due date the due-soon notice is raised. Zero turns it off.
    /// </summary>
    public int DueSoonDays { get; set; } = 3;

    /// <summary>
    /// Gets or sets for how many hours after an enrollment's access ended the upkeep keeps raising
    /// <see cref="Services.IEnrollmentObserver.RecentlyExpiredAsync"/> for it, so a timed attempt submitted at its
    /// deadline after access ended is still recorded. Zero turns it off.
    /// </summary>
    public int RecentlyExpiredHours { get; set; } = 48;
}
