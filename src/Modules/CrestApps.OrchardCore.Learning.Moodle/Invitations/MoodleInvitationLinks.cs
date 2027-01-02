namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// The pages an invitation can send a person to.
/// </summary>
/// <param name="SignIn">The login page, or <see langword="null"/> when the site has no base URL.</param>
/// <param name="ChoosePassword">The page that emails a link to choose a password, or <see langword="null"/> when there is none.</param>
/// <param name="EmailCode">The page that emails a code to sign in with, or <see langword="null"/> when there is none.</param>
public sealed record MoodleInvitationLinks(string SignIn, string ChoosePassword, string EmailCode);
