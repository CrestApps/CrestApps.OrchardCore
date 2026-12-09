namespace CrestApps.OrchardCore.Surveys.Core.Invitations;

/// <summary>
/// Who to add to an invitation list, as the Invite People page asks: users by user name, the members of a user audience
/// or a cohort, and e-mail addresses.
/// </summary>
public sealed class SurveyInviteRequest
{
    /// <summary>
    /// Gets or sets the user names of users to invite.
    /// </summary>
    public IList<string> UserNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the name of a user audience whose members to invite, or <see langword="null"/>.
    /// </summary>
    public string Audience { get; set; }

    /// <summary>
    /// Gets or sets the id of a cohort whose members to invite, or <see langword="null"/>.
    /// </summary>
    public string CohortId { get; set; }

    /// <summary>
    /// Gets or sets the e-mail addresses to invite, each <c>address</c> or <c>name, address</c>.
    /// </summary>
    public IList<string> Emails { get; set; } = [];

    /// <summary>
    /// Gets or sets whether to send the invitations now, or only create them.
    /// </summary>
    public bool SendNow { get; set; }
}
