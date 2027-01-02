namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// What a person who is invited can sign in with.
/// </summary>
public enum MoodleInvitationPassword
{
    /// <summary>
    /// The person has no password here.
    /// </summary>
    None,

    /// <summary>
    /// The password the person had in Moodle.
    /// </summary>
    Moodle,

    /// <summary>
    /// A password the person chose here.
    /// </summary>
    Own,
}
