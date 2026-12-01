using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Reports.Designer;

/// <summary>
/// The inputs of one run of a designed query besides the query itself.
/// </summary>
public sealed class ReportQueryExecutionContext
{
    /// <summary>
    /// Gets or sets the caller context passed to the data sources.
    /// </summary>
    public DataSourceContext DataSourceContext { get; set; } = new();

    /// <summary>
    /// Gets the values the person running the report entered for exposed filters, by filter identifier. When a filter
    /// identifier is present, its values replace the filter's defaults; an empty list turns the filter off.
    /// </summary>
    public IDictionary<string, IList<string>> FilterValues { get; } = new Dictionary<string, IList<string>>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the current UTC date and time.
    /// </summary>
    public DateTime UtcNow { get; set; }

    /// <summary>
    /// Gets or sets the function that converts a UTC date-time to the tenant time zone.
    /// </summary>
    public Func<DateTime, DateTime> ToLocal { get; set; } = value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

    /// <summary>
    /// Gets or sets the function that converts a date-time in the tenant time zone to UTC.
    /// </summary>
    public Func<DateTime, DateTime> ToUtc { get; set; } = value => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>
    /// Gets or sets the day weeks start on, from the site's culture, for relative date filters such as this week.
    /// </summary>
    public DayOfWeek FirstDayOfWeek { get; set; } = DayOfWeek.Sunday;

    /// <summary>
    /// Gets or sets the size limits of the run.
    /// </summary>
    public ReportQueryLimits Limits { get; set; } = new();

    /// <summary>
    /// Gets the groupings an aggregated result is regrouped by while the query runs, each the identifiers of the
    /// dimension columns to group by, an empty list for the grand total: see <see cref="ReportQueryResult.Regroup"/>.
    /// The rows behind the result aren't kept, so it can only be regrouped as asked here.
    /// </summary>
    public IList<IReadOnlyList<string>> Groupings { get; } = [];

    /// <summary>
    /// Gets or sets the reads the queries of one report run share, or <see langword="null"/> to read every data set from
    /// its data source.
    /// </summary>
    public ReportSharedReads SharedReads { get; set; }

    /// <summary>
    /// Gets or sets what the run is for, such as a report page or the designer preview, to tag its telemetry with.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the report being run, to tag its telemetry with.
    /// </summary>
    public string ReportId { get; set; }

    /// <summary>
    /// Gets or sets the title of the report being run, to tag its telemetry with.
    /// </summary>
    public string ReportTitle { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the query being run, empty for the main query, to tag its telemetry with.
    /// </summary>
    public string QueryId { get; set; }
}
