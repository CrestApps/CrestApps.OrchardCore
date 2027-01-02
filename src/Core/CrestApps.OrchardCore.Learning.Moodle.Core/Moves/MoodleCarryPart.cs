namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Something that is carried along with a record.
/// </summary>
/// <param name="Kind">The kind, as the ledger names it.</param>
/// <param name="Plan">What becomes of it.</param>
public sealed record MoodleCarryPart(string Kind, MoodleCarryPlan Plan);
