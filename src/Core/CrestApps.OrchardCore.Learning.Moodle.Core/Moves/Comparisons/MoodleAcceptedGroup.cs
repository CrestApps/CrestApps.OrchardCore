namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// The differences of a kind that one person accepted for one reason.
/// </summary>
/// <param name="Kind">The kind of record.</param>
/// <param name="Explanation">Why they were accepted.</param>
/// <param name="UserId">The id of the user who accepted them.</param>
/// <param name="Count">How many there are.</param>
public sealed record MoodleAcceptedGroup(string Kind, string Explanation, string UserId, long Count);
