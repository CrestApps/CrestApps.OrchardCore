namespace CrestApps.OrchardCore.Surveys.Core.Invitations;

/// <summary>
/// The values an invitation list is saved with, as its settings page posts them: every value is written, so a caller that
/// changes only some of them starts from the list's current values (see <see cref="SurveyInvitationListManager.Read"/>).
/// </summary>
public sealed class SurveyInvitationListSettings
{
    /// <summary>
    /// Gets or sets the name staff see.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the subject of the invitation e-mail, restricted Liquid, or <see langword="null"/> for the default.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the message of the invitation e-mail, restricted Liquid, or <see langword="null"/> for the default.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets after how many days a personal link expires, or <see langword="null"/> for never.
    /// </summary>
    public int? ExpiresAfterDays { get; set; }

    /// <summary>
    /// Gets or sets the most reminders each invitee gets, 0 to 10.
    /// </summary>
    public int ReminderCount { get; set; }

    /// <summary>
    /// Gets or sets how many days apart reminders go out, 1 to 90.
    /// </summary>
    public int ReminderEveryDays { get; set; } = 3;
}
