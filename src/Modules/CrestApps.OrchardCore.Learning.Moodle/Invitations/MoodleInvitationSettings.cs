namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// What a wave of invitations keeps on its outreach run.
/// </summary>
public sealed class MoodleInvitationSettings
{
    /// <summary>
    /// Gets or sets the Moodle site the people came from.
    /// </summary>
    public string SourceSystem { get; set; }

    /// <summary>
    /// Gets or sets whom it goes to.
    /// </summary>
    public MoodleInvitationAudience Audience { get; set; }
}
