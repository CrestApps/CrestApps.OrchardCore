namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// The records of one kind with one reason in a report.
/// </summary>
/// <param name="Kind">The kind of records.</param>
/// <param name="KindTitle">The name of the kind for people.</param>
/// <param name="Code">The code of the reason.</param>
/// <param name="Text">The reason as a sentence.</param>
/// <param name="Effect">What it means for the records.</param>
/// <param name="Count">How many records have it.</param>
public sealed record MoodleReportReason(string Kind, string KindTitle, string Code, string Text, MoodleReportEffect Effect, long Count);
