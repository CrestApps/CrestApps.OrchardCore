namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// The members of a user audience and when each last completed a survey (<see cref="SurveyAudienceParticipation"/>).
/// </summary>
public sealed class SurveyAudienceMembers
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyAudienceMembers"/> class.
    /// </summary>
    /// <param name="count">How many members the audience has.</param>
    /// <param name="members">The members read, at most <see cref="SurveyAudienceParticipation.MaxMembers"/>.</param>
    /// <param name="completed">When each person who completed the survey last completed it, by user id.</param>
    public SurveyAudienceMembers(int count, IReadOnlyList<string> members, IReadOnlyDictionary<string, DateTime?> completed)
    {
        Count = count;
        Members = members ?? [];
        Completed = completed ?? new Dictionary<string, DateTime?>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets how many members the audience has.
    /// </summary>
    public int Count { get; }

    /// <summary>
    /// Gets the members read, by user id.
    /// </summary>
    public IReadOnlyList<string> Members { get; }

    /// <summary>
    /// Gets when each person who completed the survey last completed it, by user id, members or not.
    /// </summary>
    public IReadOnlyDictionary<string, DateTime?> Completed { get; }

    /// <summary>
    /// Gets how many of the members read completed the survey.
    /// </summary>
    public int CompletedMembers
        => Members.Count(Completed.ContainsKey);
}
