namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// A course backup that was compared.
/// </summary>
/// <param name="Course">The title of the course.</param>
/// <param name="TakenUtc">When the backup was made.</param>
/// <param name="Hash">The SHA-256 hash of the file.</param>
public sealed record MoodleSignedBackup(string Course, DateTime? TakenUtc, string Hash);
