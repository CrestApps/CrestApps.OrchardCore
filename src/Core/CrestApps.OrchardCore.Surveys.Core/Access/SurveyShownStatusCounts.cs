using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Access;

/// <summary>
/// A survey's responses counted by status the way the responses list shows them (<see cref="SurveyShownCounts"/>).
/// </summary>
public sealed class SurveyShownStatusCounts
{
    /// <summary>
    /// Gets the minimum group size the counts follow, or 0 for an identified survey.
    /// </summary>
    public int MinimumGroupSize { get; init; }

    /// <summary>
    /// Gets whether no count may show: too few people completed the anonymous survey in this narrowing.
    /// </summary>
    public bool HidesAll { get; init; }

    /// <summary>
    /// Gets the statuses left out because too few responses share them.
    /// </summary>
    public IReadOnlyList<SurveyResponseStatus> HiddenStatuses { get; init; } = [];

    /// <summary>
    /// Gets the count of each status shown that has responses.
    /// </summary>
    public IReadOnlyDictionary<SurveyResponseStatus, long> Counts { get; init; } = new Dictionary<SurveyResponseStatus, long>();
}
