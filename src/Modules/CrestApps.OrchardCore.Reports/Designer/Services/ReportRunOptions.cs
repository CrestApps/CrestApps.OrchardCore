namespace CrestApps.OrchardCore.Reports.Designer.Services;

/// <summary>
/// What a run of a designed report shows besides its filters: the values people picked by clicking its visuals, and
/// the visuals to refresh when only some of them change.
/// </summary>
public sealed class ReportRunOptions
{
    /// <summary>
    /// The source of a run whose caller doesn't name one.
    /// </summary>
    public const string OtherSource = ReportRunSources.Other;

    /// <summary>
    /// The source of a run of the designer preview.
    /// </summary>
    public const string PreviewSource = ReportRunSources.Preview;

    /// <summary>
    /// Gets or sets the values picked in the visuals people can click, as keys by visual identifier. Each one filters
    /// the visuals its visual's click action names.
    /// </summary>
    public IDictionary<string, IList<string>> Selections { get; set; } = new Dictionary<string, IList<string>>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the identifiers of the visuals to show, or <see langword="null"/> to show every visual. Only the
    /// queries those visuals show run.
    /// </summary>
    public ISet<string> VisualIds { get; set; }

    /// <summary>
    /// Gets or sets what the run is for, one of the values of <see cref="ReportRunSources"/>, to tag its
    /// telemetry with, or <see langword="null"/> for <see cref="OtherSource"/>.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the column each table a viewer sorted by clicking a header is sorted by, by visual identifier. Only
    /// tables that let their viewers sort use it.
    /// </summary>
    public IDictionary<string, ReportSortDefinition> Sorts { get; set; } = new Dictionary<string, ReportSortDefinition>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the identifiers of the multi-select filters the viewer turned around, to keep the rows without the
    /// values picked. Only filters that allow it use it.
    /// </summary>
    public ISet<string> ExcludedFilterIds { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a value indicating whether the run lists only the report's filters and their choices, without
    /// computing its visuals, for a report that waits for its viewer to run it.
    /// </summary>
    public bool FiltersOnly { get; set; }
}
