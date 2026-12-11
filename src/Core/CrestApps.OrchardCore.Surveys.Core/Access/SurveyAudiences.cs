using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Access;

/// <summary>
/// The user audiences a survey names in its access settings.
/// </summary>
public static class SurveyAudiences
{
    /// <summary>
    /// Gets the audiences a survey is for: only while Who may respond is a list of audiences. The list is kept when the
    /// mode changes, and a survey now open to everyone must not still open the members of an audience it used to name.
    /// The participation report and the invitation lists let a person who may not list every audience pick only these.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <returns>The audience names.</returns>
    public static HashSet<string> Own(Survey survey)
        => survey?.Access is { Audience: SurveyAudienceMode.Audiences, AudienceIds: { } ids }
            ? new HashSet<string>(ids, StringComparer.Ordinal)
            : [];
}
