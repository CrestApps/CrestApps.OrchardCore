namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// A wave of invitations as somebody writes it.
/// </summary>
public class MoodleInvitation
{
    /// <summary>
    /// Gets or sets whom it goes to.
    /// </summary>
    public MoodleInvitationAudience Audience { get; set; }

    /// <summary>
    /// Gets or sets the subject.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the message, as plain text. How to sign in is written below it for each person.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets when the first email goes, in UTC, or <see langword="null"/> to begin at once.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets how many people get it in an hour.
    /// </summary>
    public int PerHour { get; set; } = MoodleInvitationConstants.DefaultPerHour;
}
