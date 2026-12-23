namespace CrestApps.OrchardCore.FollowUps.ViewModels;

/// <summary>
/// The settings card that says how long ended follow-ups are kept.
/// </summary>
public class FollowUpRetentionSettingsViewModel
{
    /// <summary>
    /// Gets or sets how many days a follow-up is kept after it was completed or canceled; zero keeps it forever.
    /// </summary>
    public int? RetentionDays { get; set; }
}
