namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// What the site can do for the people who are invited.
/// </summary>
/// <param name="CanSendEmail">Whether the site sends email.</param>
/// <param name="Links">The pages an invitation can send a person to.</param>
/// <param name="CarriedPasswords">How many people still have their password from Moodle.</param>
public sealed record MoodleInvitationState(bool CanSendEmail, MoodleInvitationLinks Links, int CarriedPasswords)
{
    /// <summary>
    /// Gets whether invitations can be sent: the site sends email, and knows its own address for the links in it.
    /// </summary>
    public bool IsReady
        => CanSendEmail && Links.SignIn is not null;

    /// <summary>
    /// Gets whether a person without a password finds a way in.
    /// </summary>
    public bool HasWayWithoutPassword
        => Links.ChoosePassword is not null || Links.EmailCode is not null;
}
