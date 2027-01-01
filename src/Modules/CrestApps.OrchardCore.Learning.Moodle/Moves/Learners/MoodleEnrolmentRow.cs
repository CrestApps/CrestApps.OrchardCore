namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// One enrolment of a person in a course of Moodle.
/// </summary>
/// <param name="Id">The id in Moodle.</param>
/// <param name="CohortId">The cohort in Moodle that gives it, or <see langword="null"/>.</param>
/// <param name="IsOn">Whether neither the enrolment is suspended nor its method turned off.</param>
/// <param name="StartUtc">When it begins, or <see langword="null"/>.</param>
/// <param name="EndUtc">When it ends, or <see langword="null"/>.</param>
/// <param name="GivenUtc">When the person got it.</param>
internal sealed record MoodleEnrolmentRow(string Id, string CohortId, bool IsOn, DateTime? StartUtc, DateTime? EndUtc, DateTime? GivenUtc)
{
    /// <summary>
    /// Gets whether it gives access, or gave it until it ended.
    /// </summary>
    /// <param name="utcNow">The current time, in UTC.</param>
    /// <returns><see langword="true"/> if it does.</returns>
    public bool HasBegun(DateTime utcNow)
        => IsOn && (StartUtc is null || StartUtc <= utcNow);
}
