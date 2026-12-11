namespace CrestApps.OrchardCore.Surveys.Core.Scoring;

/// <summary>
/// An accommodation to grant on a survey, as the Grant Accommodation page posts it: to a user by user name or to a user
/// audience, with extra minutes, extra attempts or another window, optionally for one context.
/// </summary>
public sealed class SurveyOverrideGrant
{
    /// <summary>
    /// Gets or sets the user name of the user it is for, or <see langword="null"/> for an audience.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the name of the user audience it is for, used when no user name is given.
    /// </summary>
    public string AudienceId { get; set; }

    /// <summary>
    /// Gets or sets the kind of record it is limited to, such as a course, or <see langword="null"/> for any.
    /// </summary>
    public string ContextKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record it is limited to, or <see langword="null"/> for any.
    /// </summary>
    public string ContextId { get; set; }

    /// <summary>
    /// Gets or sets the extra minutes of the time limit.
    /// </summary>
    public int ExtraMinutes { get; set; }

    /// <summary>
    /// Gets or sets the extra attempts.
    /// </summary>
    public int ExtraAttempts { get; set; }

    /// <summary>
    /// Gets or sets another opening time, in the user's or the site's time zone, or <see langword="null"/>.
    /// </summary>
    public DateTime? Opens { get; set; }

    /// <summary>
    /// Gets or sets another closing time, in the user's or the site's time zone, or <see langword="null"/>.
    /// </summary>
    public DateTime? Closes { get; set; }

    /// <summary>
    /// Gets or sets why it is granted. Required.
    /// </summary>
    public string Reason { get; set; }
}
