namespace CrestApps.OrchardCore.Reports.AI.Access;

/// <summary>
/// The reports the caller may open, which <see cref="OpenReportPolicy"/> hands to <see cref="ListReportsTool"/> so the list
/// shows those and no others.
/// </summary>
/// <param name="Ids">The names of the built-in reports and the IDs of the designed ones.</param>
internal sealed record OpenableReports(IReadOnlySet<string> Ids);
