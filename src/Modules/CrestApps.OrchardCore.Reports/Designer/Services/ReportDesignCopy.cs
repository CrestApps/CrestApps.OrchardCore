using CrestApps.OrchardCore.Reports.Designer.Models;

namespace CrestApps.OrchardCore.Reports.Designer.Services;

/// <summary>
/// Makes the copy of a designed report that the report list's Clone action and the <c>cloneReportDesign</c> AI tool save
/// as a new report: its query, visuals, containers, named queries and options, with no owner, sharing or share links,
/// so the person who saves it owns it and it is shared with nobody.
/// </summary>
internal static class ReportDesignCopy
{
    /// <summary>
    /// Makes a new, unsaved report from a designed report.
    /// </summary>
    /// <param name="design">The report to copy.</param>
    /// <param name="displayText">The copy's title, such as "Sales (copy)".</param>
    /// <returns>The copy.</returns>
    public static ReportDesign Create(ReportDesign design, string displayText)
    {
        ArgumentNullException.ThrowIfNull(design);

        return new ReportDesign
        {
            DisplayText = displayText,
            Description = design.Description,
            GroupId = design.GroupId,
            Query = design.Query,
            Visuals = design.Visuals,
            Containers = design.Containers,
            Queries = design.Queries,
            AllowExport = design.AllowExport,
            RunOnRequest = design.RunOnRequest,
        };
    }
}
