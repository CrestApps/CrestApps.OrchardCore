using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;

namespace CrestApps.OrchardCore.Reports.AI;

/// <summary>
/// The period and filter values a tool runs or exports a report with, as the tool received them.
/// </summary>
internal sealed class ReportRunArguments
{
    /// <summary>
    /// The JSON schema of the period and filter arguments that <c>runReport</c> and <c>exportReport</c> share.
    /// </summary>
    public const string SchemaProperties =
    """
        "from": {
          "type": "string",
          "description": "The first day of the period, as yyyy-MM-dd in the user's time zone. Leave both from and to out for the report's default period."
        },
        "to": {
          "type": "string",
          "description": "The last day of the period, included, as yyyy-MM-dd in the user's time zone."
        },
        "allTime": {
          "type": "boolean",
          "description": "Run on every date instead of a period. A built-in report accepts it only when getReport says acceptsAllTime."
        },
        "filters": {
          "type": "object",
          "description": "Designed reports only: the values of the report's filters by filter id from getReport, each a list of texts; a range takes [from, to] with dates as yyyy-MM-dd; an empty list clears the filter. Filters left out keep their default values.",
          "additionalProperties": {
            "type": "array",
            "items": {
              "type": "string"
            }
          }
        },
        "exclude": {
          "type": "array",
          "items": { "type": "string" },
          "description": "Designed reports only: the ids of filters to turn around, keeping every row except the values given; only filters getReport shows with allowExclude."
        },
        "sort": {
          "type": "object",
          "description": "Designed reports only: how to sort each table getReport shows with allowSorting, by visual id: a column id, with a leading - for descending, such as { \"orders\": \"-total\" }.",
          "additionalProperties": { "type": "string" }
        }
    """;

    /// <summary>
    /// Gets the first day of the period, if given.
    /// </summary>
    public DateOnly? From { get; init; }

    /// <summary>
    /// Gets the last day of the period, if given.
    /// </summary>
    public DateOnly? To { get; init; }

    /// <summary>
    /// Gets a value indicating whether every date is wanted.
    /// </summary>
    public bool AllTime { get; init; }

    /// <summary>
    /// Gets the filter values by filter id, or <see langword="null"/> when none were given.
    /// </summary>
    public Dictionary<string, IList<string>> Filters { get; init; }

    /// <summary>
    /// Gets the ids of the filters to turn around, or <see langword="null"/> when none were given.
    /// </summary>
    public IList<string> Exclude { get; init; }

    /// <summary>
    /// Gets the column each table is sorted by, by visual id: a column id, with a leading <c>-</c> for descending; or
    /// <see langword="null"/> when none were given.
    /// </summary>
    public Dictionary<string, string> Sort { get; init; }

    /// <summary>
    /// Gets a value indicating whether a period or every date was asked for.
    /// </summary>
    public bool HasPeriod => From.HasValue || To.HasValue || AllTime;

    /// <summary>
    /// Checks the arguments for a built-in report, which takes the period only.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <returns>The problem to tell the model, or <see langword="null"/>.</returns>
    public string CheckFor(ReportDescriptor report)
    {
        if (Filters is { Count: > 0 } || Exclude is { Count: > 0 } || Sort is { Count: > 0 })
        {
            return "A built-in report takes only the period (from, to or allTime) here; its other filters are set on its page. Leave filters, exclude and sort out.";
        }

        if (AllTime && report.DefaultDateRange is null)
        {
            return "This report does not run on every date. Give from and to.";
        }

        return CheckPeriod();
    }

    /// <summary>
    /// Checks the arguments for a designed report: every filter must be one its viewers can change.
    /// </summary>
    /// <param name="design">The report.</param>
    /// <returns>The problem to tell the model, or <see langword="null"/>.</returns>
    public string CheckFor(ReportDesign design)
    {
        var exposed = ReportToolCatalog.GetExposedFilters(design).Select(filter => filter.Id).ToHashSet(StringComparer.Ordinal);
        var unknown = (Filters?.Keys ?? Enumerable.Empty<string>()).Where(id => !exposed.Contains(id)).ToArray();

        if (unknown.Length > 0)
        {
            return exposed.Count == 0
                ? "This report has no filters its viewers can change. Leave filters out."
                : $"This report has no filter {string.Join(", ", unknown.Select(id => $"'{id}'"))} its viewers can change. Its filters are: {string.Join(", ", exposed)}.";
        }

        // As the report page: only a filter that allows it is turned around, and only a table that lets its viewers sort
        // it is sorted, by one of its query's columns.
        var excludable = ReportToolCatalog.GetExposedFilters(design).Where(filter => filter.AllowExclude).Select(filter => filter.Id).ToHashSet(StringComparer.Ordinal);
        var notExcludable = (Exclude ?? []).Where(id => !excludable.Contains(id)).ToArray();

        if (notExcludable.Length > 0)
        {
            return $"The filter {string.Join(", ", notExcludable.Select(id => $"'{id}'"))} can't be turned around: the report allows it only for {(excludable.Count == 0 ? "no filter" : string.Join(", ", excludable))}.";
        }

        foreach (var (visualId, sort) in Sort ?? [])
        {
            var visual = design.Visuals?.FirstOrDefault(candidate => candidate is not null && string.Equals(candidate.Id, visualId, StringComparison.Ordinal));

            if (visual is null || visual.Type != ReportVisualType.Table || !visual.AllowSorting)
            {
                return $"The visual '{visualId}' is not a table its viewers can sort. Leave it out of sort.";
            }

            var columnId = sort?.TrimStart('-');
            var query = design.GetQueries().FirstOrDefault(candidate => string.Equals(candidate.Id ?? string.Empty, visual.QueryId ?? string.Empty, StringComparison.Ordinal))?.Query;

            if (string.IsNullOrEmpty(columnId) || query?.Columns?.Any(column => string.Equals(column?.Id, columnId, StringComparison.Ordinal)) != true)
            {
                return $"The table '{visualId}' has no column '{columnId}' to sort by.";
            }
        }

        return CheckPeriod();
    }

    /// <summary>
    /// Sets the filters to turn around and the tables' sorts on the options of a run of a designed report.
    /// </summary>
    /// <param name="options">The options of the run.</param>
    /// <returns>The options.</returns>
    public ReportRunOptions ApplyTo(ReportRunOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        foreach (var id in Exclude ?? [])
        {
            options.ExcludedFilterIds.Add(id);
        }

        foreach (var (visualId, sort) in Sort ?? [])
        {
            options.Sorts[visualId] = new ReportSortDefinition
            {
                ColumnId = sort.TrimStart('-'),
                Descending = sort.StartsWith('-'),
            };
        }

        return options;
    }

    /// <summary>
    /// Gets the period of a designed report run, set on its first date filter its viewers can change.
    /// </summary>
    /// <returns>The period, or <see langword="null"/> to keep the filters' values.</returns>
    public ReportRunPeriod GetPeriod()
        => AllTime ? new ReportRunPeriod(null, null) : HasPeriod ? new ReportRunPeriod(From, To) : null;

    private string CheckPeriod()
    {
        if (AllTime && (From.HasValue || To.HasValue))
        {
            return "Give either allTime or a period (from and to), not both.";
        }

        if (From.HasValue && To.HasValue && From > To)
        {
            return "The first day (from) is after the last day (to).";
        }

        return null;
    }
}
