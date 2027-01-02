namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Whom a wave of invitations goes to, of the people a move made an account for.
/// </summary>
public enum MoodleInvitationAudience
{
    /// <summary>
    /// Everybody who got no invitation yet.
    /// </summary>
    NotInvited,

    /// <summary>
    /// Everybody who has no password of their own here yet, invited before or not.
    /// </summary>
    NoPassword,
}
