using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// Who to invite to which survey.
/// </summary>
public sealed class SurveyInvitationRequest
{
    /// <summary>
    /// Gets or sets the id of the survey.
    /// </summary>
    public string SurveyId { get; set; }

    /// <summary>
    /// Gets or sets the id of the invitation collector, or <see langword="null"/> for the survey's first one.
    /// </summary>
    public string CollectorId { get; set; }

    /// <summary>
    /// Gets or sets the id of the user to invite, or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the party to invite, or <see langword="null"/>.
    /// </summary>
    public PartyRef? Recipient { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address to invite, or <see langword="null"/>.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// Gets or sets the name of the person invited, or <see langword="null"/>.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// Gets or sets what the response will belong to, or <see langword="null"/>.
    /// </summary>
    public RecordRef? Context { get; set; }

    /// <summary>
    /// Gets or sets what the invitation is for, such as one completion of one course, or <see langword="null"/>. A
    /// recipient gets one invitation of a list for each reference, so they can be asked again about something else;
    /// without one they get a single invitation of the list, which inviting them again sends again.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets what the person is asked about, such as a course's title, which the default message names, or
    /// <see langword="null"/>. A message template reads it as <c>Invitation.About</c>.
    /// </summary>
    public string About { get; set; }

    /// <summary>
    /// Gets or sets the values of the survey's hidden variables, which its texts and logic may use. On an anonymous survey
    /// never give a value that tells who answers.
    /// </summary>
    public Dictionary<string, string> Variables { get; set; } = [];

    /// <summary>
    /// Gets or sets the properties the response gets, such as the id of the course it is about. On an anonymous survey
    /// never give a value that tells who answers.
    /// </summary>
    public Dictionary<string, string> Properties { get; set; } = [];

    /// <summary>
    /// Gets or sets when the link expires, in UTC, or <see langword="null"/>.
    /// </summary>
    public DateTime? ExpiresUtc { get; set; }
}
