using CrestApps.OrchardCore.Learning.Moodle.Invitations;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The fields of a wave of invitations.
/// </summary>
public class MoodleInvitationFieldsViewModel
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
    /// Gets or sets the message.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets when the first email goes, in the time zone of the person who writes it.
    /// </summary>
    public DateTime? Start { get; set; }

    /// <summary>
    /// Gets or sets how many people get it in an hour.
    /// </summary>
    public int? PerHour { get; set; }
}
