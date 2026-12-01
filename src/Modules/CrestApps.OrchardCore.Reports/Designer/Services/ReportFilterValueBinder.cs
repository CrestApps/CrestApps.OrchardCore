using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Reports.Designer.Services;

/// <summary>
/// Reads the values of exposed filters from a report's query string. A filter posts its values as <c>f.{id}</c>, a range
/// as <c>f.{id}.from</c> and <c>f.{id}.to</c>. The form also posts <c>applied=1</c>; without it the report opens with
/// its default filter values.
/// </summary>
public static class ReportFilterValueBinder
{
    /// <summary>
    /// The name of the field that marks a submitted filter form.
    /// </summary>
    public const string AppliedField = "applied";

    /// <summary>
    /// Builds the name of the field that carries a filter value.
    /// </summary>
    /// <param name="filterId">The filter identifier.</param>
    /// <param name="part">The range part (<c>from</c> or <c>to</c>), or <see langword="null"/>.</param>
    /// <returns>The field name.</returns>
    public static string FieldName(string filterId, string part = null)
    {
        return part is null ? $"f.{filterId}" : $"f.{filterId}.{part}";
    }

    /// <summary>
    /// Reads the submitted filter values.
    /// </summary>
    /// <param name="query">The query string.</param>
    /// <param name="filters">The report filters.</param>
    /// <returns>The values by filter identifier, or <see langword="null"/> when the filter form was not submitted.</returns>
    public static IDictionary<string, IList<string>> Bind(IQueryCollection query, IEnumerable<ReportFilterDefinition> filters)
    {
        if (query is null || !string.Equals(query[AppliedField], "1", StringComparison.Ordinal))
        {
            return null;
        }

        var values = new Dictionary<string, IList<string>>(StringComparer.Ordinal);

        foreach (var filter in filters ?? [])
        {
            if (filter is null || !filter.Exposed || string.IsNullOrEmpty(filter.Id))
            {
                continue;
            }

            var from = query[FieldName(filter.Id, "from")].ToString();
            var to = query[FieldName(filter.Id, "to")].ToString();

            if (query.ContainsKey(FieldName(filter.Id, "from")) || query.ContainsKey(FieldName(filter.Id, "to")))
            {
                values[filter.Id] = string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to)
                    ? []
                    : [from.Trim(), NormalizeUpperBound(to.Trim())];

                continue;
            }

            values[filter.Id] = query[FieldName(filter.Id)]
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Take(500)
                .ToList();
        }

        return values;
    }

    /// <summary>
    /// Turns an upper bound picked as <c>23:59</c> into <c>23:59:59</c> so it keeps the whole last minute.
    /// </summary>
    /// <param name="value">The upper bound.</param>
    /// <returns>The adjusted bound.</returns>
    /// <summary>
    /// The name of the query string field that lists the visuals to refresh, separated by commas, when only the visuals
    /// a click filters change.
    /// </summary>
    public const string RefreshField = "rv";

    /// <summary>
    /// The prefix of the query string field that holds the column a viewer sorted a table by: <c>sort.{visualId}</c>
    /// holds the column identifier, preceded by <c>-</c> for a descending sort.
    /// </summary>
    public const string SortFieldPrefix = "sort.";

    /// <summary>
    /// The part of the name of the field that turns a multi-select filter around: <c>f.{filterId}.not=1</c> keeps the
    /// rows without the values picked.
    /// </summary>
    public const string ExcludePart = "not";

    /// <summary>
    /// Builds the name of the field that holds the column a viewer sorted a table by.
    /// </summary>
    /// <param name="visualId">The identifier of the table visual.</param>
    /// <returns>The field name.</returns>
    public static string SortFieldName(string visualId)
    {
        return SortFieldPrefix + visualId;
    }

    /// <summary>
    /// Reads the values picked by clicking a report's visuals (<c>sel.{visualId}</c>, possibly several times; an empty
    /// value picks a missing value) and the visuals to refresh.
    /// </summary>
    /// <param name="query">The request query string.</param>
    /// <returns>The run options.</returns>
    public static ReportRunOptions BindSelections(IQueryCollection query)
    {
        var options = new ReportRunOptions();

        if (query is null)
        {
            return options;
        }

        foreach (var (name, values) in query)
        {
            if (!name.StartsWith(ReportSelectionKeys.FieldPrefix, StringComparison.Ordinal) || options.Selections.Count >= 50)
            {
                continue;
            }

            var visualId = name[ReportSelectionKeys.FieldPrefix.Length..];

            if (visualId.Length == 0 || visualId.Length > 100)
            {
                continue;
            }

            options.Selections[visualId] = values
                .Where(value => value is not null)
                .Select(value => value.Length > ReportSelectionKeys.MaxKeyLength ? value[..ReportSelectionKeys.MaxKeyLength] : value)
                .Distinct(StringComparer.Ordinal)
                .Take(ReportSelectionKeys.MaxKeys)
                .ToList();
        }

        foreach (var (name, values) in query)
        {
            if (name.StartsWith(SortFieldPrefix, StringComparison.Ordinal) && options.Sorts.Count < 50)
            {
                var visualId = name[SortFieldPrefix.Length..];
                var value = values.ToString().Trim();
                var descending = value.StartsWith('-');
                var columnId = descending ? value[1..] : value;

                if (visualId.Length is > 0 and <= 100 && columnId.Length is > 0 and <= 100)
                {
                    options.Sorts[visualId] = new ReportSortDefinition
                    {
                        ColumnId = columnId,
                        Descending = descending,
                    };
                }

                continue;
            }

            var suffix = "." + ExcludePart;

            if (name.StartsWith("f.", StringComparison.Ordinal) &&
                name.EndsWith(suffix, StringComparison.Ordinal) &&
                name.Length > 2 + suffix.Length &&
                string.Equals(values.ToString(), "1", StringComparison.Ordinal) &&
                options.ExcludedFilterIds.Count < 100)
            {
                options.ExcludedFilterIds.Add(name[2..^suffix.Length]);
            }
        }

        var refresh = query[RefreshField].ToString();

        if (!string.IsNullOrWhiteSpace(refresh))
        {
            options.VisualIds = refresh
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Take(100)
                .ToHashSet(StringComparer.Ordinal);
        }

        return options;
    }

    public static string NormalizeUpperBound(string value)
    {
        if (!string.IsNullOrEmpty(value) && value.EndsWith("T23:59", StringComparison.Ordinal))
        {
            return value + ":59";
        }

        return value;
    }
}
