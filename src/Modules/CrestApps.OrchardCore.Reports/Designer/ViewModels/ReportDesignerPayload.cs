using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Reports.Designer.Models;

namespace CrestApps.OrchardCore.Reports.Designer.ViewModels;

/// <summary>
/// The JSON the designer page sends and receives: a report or a view being designed.
/// </summary>
public class ReportDesignerPayload
{
    /// <summary>
    /// Gets or sets the identifier of the stored report or view, or <see langword="null"/> for a new one.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the title of the report or the name of the view.
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the report's group, or <see langword="null"/> for a report in no group.
    /// </summary>
    public string GroupId { get; set; }

    /// <summary>
    /// Gets or sets the query.
    /// </summary>
    public ReportQueryDefinition Query { get; set; } = new();

    /// <summary>
    /// Gets or sets the report visuals.
    /// </summary>
    public IList<ReportVisualDefinition> Visuals { get; set; } = [];

    /// <summary>
    /// Gets or sets the containers that frame the visuals.
    /// </summary>
    public IList<ReportContainerDefinition> Containers { get; set; } = [];

    /// <summary>
    /// Gets or sets the queries the report runs besides its main query.
    /// </summary>
    public IList<ReportNamedQuery> Queries { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the report is pinned to the admin menu.
    /// </summary>
    public bool ShowInAdminMenu { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether people the report is shared with may export it.
    /// </summary>
    public bool AllowExport { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the report waits for its viewer to run it.
    /// </summary>
    public bool RunOnRequest { get; set; }

    /// <summary>
    /// Gets or sets the user names the report is shared with.
    /// </summary>
    public IList<string> SharedUserNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the roles the report is shared with.
    /// </summary>
    public IList<string> SharedRoles { get; set; } = [];

    /// <summary>
    /// Gets or sets how often a view's result is refreshed and stored, in minutes; <c>0</c> runs the view live.
    /// </summary>
    public int RefreshIntervalMinutes { get; set; }

    /// <summary>
    /// Gets or sets the values entered for exposed filters in the preview.
    /// </summary>
    public Dictionary<string, IList<string>> FilterValues { get; set; }

    /// <summary>
    /// Gets or sets the values picked by clicking the preview's visuals, as keys by visual identifier.
    /// </summary>
    public Dictionary<string, IList<string>> Selections { get; set; }

    /// <summary>
    /// Gets or sets the revision of the report the builder's changes are based on.
    /// </summary>
    public long Revision { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to save even when someone else changed the report since
    /// <see cref="Revision"/>.
    /// </summary>
    public bool Force { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the report has unpublished changes, which the builder shows.
    /// </summary>
    public bool HasDraft { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the report was never published and exists only as its draft.
    /// </summary>
    public bool IsUnpublished { get; set; }

    /// <summary>
    /// Gets or sets who last changed the unpublished changes.
    /// </summary>
    public string DraftModifiedBy { get; set; }

    /// <summary>
    /// Gets or sets when the unpublished changes last changed, in UTC.
    /// </summary>
    public DateTime? DraftModifiedUtc { get; set; }

    /// <summary>
    /// Creates the payload of a report as the builder edits it.
    /// </summary>
    /// <param name="workingCopy">The report's working copy.</param>
    /// <returns>The payload.</returns>
    public static ReportDesignerPayload From(Services.ReportDesignWorkingCopy workingCopy)
    {
        ArgumentNullException.ThrowIfNull(workingCopy);

        var payload = From(workingCopy.Design);

        payload.Revision = workingCopy.Revision;
        payload.HasDraft = workingCopy.HasDraft;
        payload.IsUnpublished = workingCopy.IsUnpublished;
        payload.DraftModifiedBy = workingCopy.ModifiedByName;
        payload.DraftModifiedUtc = workingCopy.ModifiedUtc is { } modifiedUtc ? DateTime.SpecifyKind(modifiedUtc, DateTimeKind.Utc) : null;

        return payload;
    }

    /// <summary>
    /// Creates a payload from a stored report.
    /// </summary>
    /// <param name="design">The report.</param>
    /// <returns>The payload.</returns>
    public static ReportDesignerPayload From(ReportDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);

        return new ReportDesignerPayload
        {
            Id = design.ItemId,
            DisplayText = design.DisplayText,
            Description = design.Description,
            GroupId = design.GroupId,
            Query = design.Query,
            Visuals = design.Visuals,
            Containers = design.Containers,
            Queries = design.Queries,
            ShowInAdminMenu = design.ShowInAdminMenu,
            AllowExport = design.AllowExport,
            RunOnRequest = design.RunOnRequest,
            SharedUserNames = design.SharedUserNames,
            SharedRoles = design.SharedRoles,
        };
    }

    /// <summary>
    /// Creates a payload from a stored view.
    /// </summary>
    /// <param name="view">The view.</param>
    /// <returns>The payload.</returns>
    public static ReportDesignerPayload From(ReportView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        return new ReportDesignerPayload
        {
            Id = view.ItemId,
            DisplayText = view.DisplayText,
            Description = view.Description,
            Query = view.Query,
            RefreshIntervalMinutes = view.RefreshIntervalMinutes,
        };
    }

    /// <summary>
    /// Converts the payload to an unsaved report.
    /// </summary>
    /// <returns>The report.</returns>
    public ReportDesign ToDesign()
    {
        return new ReportDesign
        {
            ItemId = Id,
            DisplayText = DisplayText,
            Description = Description,
            GroupId = GroupId,
            Query = Query,
            Visuals = Visuals,
            Containers = Containers,
            Queries = Queries,
            ShowInAdminMenu = ShowInAdminMenu,
            AllowExport = AllowExport,
            RunOnRequest = RunOnRequest,
            SharedUserNames = SharedUserNames,
            SharedRoles = SharedRoles,
        };
    }

    /// <summary>
    /// Converts the payload to an unsaved view.
    /// </summary>
    /// <returns>The view.</returns>
    public ReportView ToView()
    {
        return new ReportView
        {
            ItemId = Id,
            DisplayText = DisplayText,
            Description = Description,
            Query = Query,
            RefreshIntervalMinutes = RefreshIntervalMinutes,
        };
    }
}

/// <summary>
/// The JSON options shared by the designer page and its endpoints: camel-case names and enums written as names.
/// </summary>
public static class ReportDesignerJson
{
    /// <summary>
    /// Gets the serializer options.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            MaxDepth = 32,
        };

        options.Converters.Add(new JsonStringEnumConverter());

        return options;
    }
}
