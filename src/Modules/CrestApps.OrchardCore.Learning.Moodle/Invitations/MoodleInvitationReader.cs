namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// The person who reads an invitation.
/// </summary>
/// <param name="Name">What they are called.</param>
/// <param name="UserName">The name they sign in with.</param>
/// <param name="Password">What they can sign in with.</param>
public sealed record MoodleInvitationReader(string Name, string UserName, MoodleInvitationPassword Password);
