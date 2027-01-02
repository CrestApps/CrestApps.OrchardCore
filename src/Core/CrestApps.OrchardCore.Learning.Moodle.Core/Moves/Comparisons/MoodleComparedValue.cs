namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// One value a comparison looked at, in words.
/// </summary>
/// <param name="Field">What it is.</param>
/// <param name="InMoodle">The value in Moodle.</param>
/// <param name="Here">The value here.</param>
/// <param name="IsSame">Whether both are the same.</param>
public sealed record MoodleComparedValue(string Field, string InMoodle, string Here, bool IsSame);
