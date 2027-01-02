namespace CrestApps.OrchardCore.OfficeEvaluation.Results;

/// <summary>
/// A part of a report, which is written as Markdown and as HTML.
/// </summary>
/// <param name="Title">The heading.</param>
/// <param name="Text">The sentences under it.</param>
/// <param name="Columns">The names of the columns of its table, or nothing without a table.</param>
/// <param name="Rows">The rows of the table.</param>
internal sealed record ReportSection(string Title, IReadOnlyList<string> Text, IReadOnlyList<string> Columns = null, IReadOnlyList<IReadOnlyList<string>> Rows = null);
