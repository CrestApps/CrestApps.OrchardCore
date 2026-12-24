using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;

namespace CrestApps.OrchardCore.Reports.Designer.Models;

/// <summary>
/// A report designed in the report builder: the query that reads and shapes its data, the visuals that present the
/// result, where it appears in the admin menu, and who it is shared with.
/// </summary>
public sealed class ReportDesign : CatalogItem, IDisplayTextAwareModel, IModifiedUtcAwareModel, ICloneable<ReportDesign>
{
    /// <summary>
    /// Gets or sets the report title.
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets the description shown above the report.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the <see cref="ReportGroup"/> the report is listed under, in the admin menu and
    /// the report list, or <see langword="null"/> for a report in no group.
    /// </summary>
    public string GroupId { get; set; }

    /// <summary>
    /// Gets or sets the free-text category of a report saved before report groups existed. The upgrade step turns each
    /// category into a group and clears it, and an imported report's category names its group.
    /// </summary>
    [Obsolete("Replaced by GroupId. Read only to turn a category saved before report groups into a group.")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string Category { get; set; }

    /// <summary>
    /// Gets or sets the query that reads and shapes the report data.
    /// </summary>
    public ReportQueryDefinition Query { get; set; } = new();

    /// <summary>
    /// Gets or sets the visuals, in display order.
    /// </summary>
    public IList<ReportVisualDefinition> Visuals { get; set; } = [];

    /// <summary>
    /// Gets or sets the containers that frame visuals on the report page.
    /// </summary>
    public IList<ReportContainerDefinition> Containers { get; set; } = [];

    /// <summary>
    /// Gets or sets the queries the report runs besides <see cref="Query"/>.
    /// </summary>
    public IList<ReportNamedQuery> Queries { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the report has its own item under Reports in the admin menu.
    /// </summary>
    public bool ShowInAdminMenu { get; set; }

    /// <summary>
    /// Gets or sets the user names of the people the report is shared with.
    /// </summary>
    public IList<string> SharedUserNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of the roles the report is shared with. The built-in <c>Anonymous</c> role shares the
    /// report with everyone, including visitors who are not signed in; <c>Authenticated</c> shares it with everyone
    /// who is signed in.
    /// </summary>
    public IList<string> SharedRoles { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether people the report is shared with may export it.
    /// </summary>
    public bool AllowExport { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the report waits for its viewer to run it, like Tableau's paused auto
    /// updates: it opens with its filters and their choices only, and shows data once the viewer clicks Run Report.
    /// Exports, workflows, scheduled emails and dashboard widgets always run it.
    /// </summary>
    public bool RunOnRequest { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the user who owns the report. The report reads its data with the owner's access.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the user name of the person who created the report.
    /// </summary>
    public string Author { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the report was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the report was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Lists the queries of the report: the main query first, with no identifier, then the others.
    /// </summary>
    /// <returns>The queries.</returns>
    public IEnumerable<ReportNamedQuery> GetQueries()
    {
        yield return new ReportNamedQuery { Query = Query ?? new ReportQueryDefinition() };

        foreach (var query in Queries ?? [])
        {
            if (query is not null && !string.IsNullOrEmpty(query.Id))
            {
                yield return query;
            }
        }
    }

    /// <summary>
    /// Lists the filters of every query of the report. Viewer filters with the same identifier in several queries share
    /// one control.
    /// </summary>
    /// <returns>The filters.</returns>
    public IEnumerable<ReportFilterDefinition> GetFilters()
    {
        return GetQueries().SelectMany(query => query.Query?.Filters ?? []).Where(filter => filter is not null);
    }

    /// <summary>
    /// Creates a deep copy of the report so a cached instance is never changed by the code that reads it.
    /// </summary>
    /// <returns>The copy.</returns>
    public ReportDesign Clone()
    {
        return JsonSerializer.Deserialize<ReportDesign>(JsonSerializer.SerializeToUtf8Bytes(this));
    }
}
