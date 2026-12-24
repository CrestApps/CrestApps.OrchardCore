using CrestApps.OrchardCore.Reports.Models;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Reports.Designer.Services;

/// <summary>
/// Cleans up designs and views received from the designer before they are validated and saved: missing lists become
/// empty, text is trimmed, widths are clamped, and an exposed filter's operator is made to match its control.
/// </summary>
public static class ReportDesignNormalizer
{
    /// <summary>
    /// The longest title, label, or name accepted.
    /// </summary>
    public const int MaxNameLength = 200;

    /// <summary>
    /// The most color rules a column keeps.
    /// </summary>
    public const int MaxColorRules = 20;

    /// <summary>
    /// The most reference lines a chart keeps.
    /// </summary>
    public const int MaxReferenceLines = 10;

    /// <summary>
    /// The most choices a filter keeps in a typed list.
    /// </summary>
    public const int MaxFilterListItems = 500;

    /// <summary>
    /// Normalizes a query in place.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>The same query, or a new empty one when <paramref name="query"/> is <see langword="null"/>.</returns>
    public static ReportQueryDefinition Normalize(ReportQueryDefinition query)
    {
        query ??= new ReportQueryDefinition();
        query.DataSets = (query.DataSets ?? []).Where(dataSet => dataSet is not null).ToList();
        query.Joins = (query.Joins ?? []).Where(join => join is not null).ToList();
        query.CalculatedFields = (query.CalculatedFields ?? []).Where(field => field is not null).ToList();
        query.Filters = (query.Filters ?? []).Where(filter => filter is not null).ToList();
        query.Columns = (query.Columns ?? []).Where(column => column is not null).ToList();
        query.Sorts = (query.Sorts ?? []).Where(sort => sort is not null).ToList();

        foreach (var dataSet in query.DataSets)
        {
            dataSet.Alias = dataSet.Alias?.Trim();
            dataSet.DisplayName = Truncate(dataSet.DisplayName);
        }

        foreach (var join in query.Joins)
        {
            join.Conditions = (join.Conditions ?? []).Where(condition => condition is not null).ToList();
        }

        query.Joins = MergeJoins(query.Joins);

        foreach (var field in query.CalculatedFields)
        {
            field.Name = field.Name?.Trim();
            field.Label = Truncate(field.Label);
        }

        foreach (var column in query.Columns)
        {
            column.Label = Truncate(column.Label);
            column.Format = Truncate(column.Format);
            column.Colors = Normalize(column.Colors);
            column.Link = Normalize(column.Link);
        }

        foreach (var filter in query.Filters)
        {
            filter.Label = Truncate(filter.Label);
            filter.Values = (filter.Values ?? []).Select(value => value ?? string.Empty).Take(500).ToList();
            filter.OptionSource = Normalize(filter.OptionSource);

            if (filter.Exposed)
            {
                filter.Operator = filter.Control switch
                {
                    ReportFilterControl.DateRange or ReportFilterControl.NumberRange => DataFilterOperator.Between,
                    ReportFilterControl.MultiSelect when filter.Operator != DataFilterOperator.NotIn => DataFilterOperator.In,
                    ReportFilterControl.Select when filter.Operator != DataFilterOperator.NotEquals => DataFilterOperator.Equals,
                    ReportFilterControl.Boolean => DataFilterOperator.Equals,
                    ReportFilterControl.RelativeDate => DataFilterOperator.InLastDays,
                    _ => filter.Operator,
                };
            }
        }

        return query;
    }

    /// <summary>
    /// Cleans the link of a column: templates are trimmed and kept to <see cref="ReportLinkTemplates.MaxLength"/>
    /// characters, and a link without an address becomes <see langword="null"/>.
    /// </summary>
    /// <param name="link">The link received.</param>
    /// <returns>The cleaned link, or <see langword="null"/> when it links nowhere.</returns>
    public static ReportColumnLink Normalize(ReportColumnLink link)
    {
        var url = TruncateTemplate(link?.Url);

        if (link is null || string.IsNullOrEmpty(url))
        {
            return null;
        }

        link.Url = url;
        link.Text = TruncateTemplate(link.Text);

        return link;
    }

    /// <summary>
    /// Cleans where a filter takes its choices from: names are trimmed, a typed list keeps at most
    /// <see cref="MaxFilterListItems"/> choices with a value, and the values in the report's data become
    /// <see langword="null"/>, the default.
    /// </summary>
    /// <param name="source">The source received.</param>
    /// <returns>The cleaned source, or <see langword="null"/> for the values in the report's data.</returns>
    public static ReportFilterOptionSource Normalize(ReportFilterOptionSource source)
    {
        if (source is null || source.Kind == ReportFilterOptionKind.Data || !Enum.IsDefined(source.Kind))
        {
            return null;
        }

        source.Source = TrimToNull(source.Source);
        source.DataSet = TrimToNull(source.DataSet);
        source.ValueField = TrimToNull(source.ValueField);
        source.TextField = TrimToNull(source.TextField);
        source.Items = source.Kind == ReportFilterOptionKind.List
            ? (source.Items ?? [])
                .Where(item => !string.IsNullOrWhiteSpace(item?.Value))
                .Select(item => new ReportFilterListItem { Value = Truncate(item.Value.Trim()), Text = Truncate(item.Text) })
                .Take(MaxFilterListItems)
                .ToList()
            : [];

        if (source.Kind == ReportFilterOptionKind.List)
        {
            source.Source = null;
            source.DataSet = null;
            source.ValueField = null;
            source.TextField = null;
        }

        return source;
    }

    private static string TrimToNull(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : Truncate(value.Trim());
    }

    private static string TruncateTemplate(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        value = value.Trim();

        return value.Length > ReportLinkTemplates.MaxLength ? value[..ReportLinkTemplates.MaxLength] : value;
    }

    /// <summary>
    /// Normalizes visuals in place.
    /// </summary>
    /// <param name="visuals">The visuals.</param>
    /// <returns>The cleaned list.</returns>
    public static IList<ReportVisualDefinition> Normalize(IList<ReportVisualDefinition> visuals)
    {
        var list = (visuals ?? []).Where(visual => visual is not null).ToList();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var visual in list)
        {
            // Sections, containers and click actions find a visual by its identifier, so each has its own.
            visual.Id = visual.Id?.Trim();

            if (string.IsNullOrEmpty(visual.Id) || !ids.Add(visual.Id))
            {
                var next = 1;

                while (!ids.Add("v" + next))
                {
                    next++;
                }

                visual.Id = "v" + next;
            }

            visual.QueryId = string.IsNullOrWhiteSpace(visual.QueryId) ? null : visual.QueryId.Trim();
            visual.Title = Truncate(visual.Title);
            visual.Width = Math.Clamp(visual.Width, 1, 12);
            visual.ColumnIds = (visual.ColumnIds ?? []).Where(id => !string.IsNullOrEmpty(id)).ToList();
            visual.ValueColumnIds = (visual.ValueColumnIds ?? []).Where(id => !string.IsNullOrEmpty(id)).ToList();
            visual.ContainerId = string.IsNullOrWhiteSpace(visual.ContainerId) ? null : visual.ContainerId.Trim();
            visual.ReferenceLines = (visual.ReferenceLines ?? []).Where(line => line is not null).Take(MaxReferenceLines).ToList();

            foreach (var line in visual.ReferenceLines)
            {
                line.ColumnId = string.IsNullOrWhiteSpace(line.ColumnId) ? null : line.ColumnId.Trim();
                line.Label = Truncate(line.Label);
            }
        }

        return list;
    }

    /// <summary>
    /// Cleans the queries a report runs besides its main one: drops empty entries and those without an identifier or
    /// with one already used, and normalizes each query.
    /// </summary>
    /// <param name="queries">The queries received.</param>
    /// <returns>The cleaned queries.</returns>
    public static IList<ReportNamedQuery> Normalize(IList<ReportNamedQuery> queries)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<ReportNamedQuery>();

        foreach (var query in queries ?? [])
        {
            var id = query?.Id?.Trim();

            if (string.IsNullOrEmpty(id) || !ids.Add(id))
            {
                continue;
            }

            query.Id = id;
            query.Name = Truncate(query.Name);
            query.Query = Normalize(query.Query);
            list.Add(query);
        }

        return list;
    }

    /// <summary>
    /// Cleans the containers of a report: drops empty entries and those without an identifier or with one already
    /// used, and keeps widths and heights in range.
    /// </summary>
    /// <param name="containers">The containers received.</param>
    /// <returns>The cleaned containers.</returns>
    public static IList<ReportContainerDefinition> Normalize(IList<ReportContainerDefinition> containers)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<ReportContainerDefinition>();

        foreach (var container in containers ?? [])
        {
            var id = container?.Id?.Trim();

            if (string.IsNullOrEmpty(id) || !ids.Add(id))
            {
                continue;
            }

            container.Id = id;
            container.Title = Truncate(container.Title);
            container.Width = Math.Clamp(container.Width, 1, 12);
            container.Height = Math.Clamp(container.Height, 0, ReportContainerDefinition.MaxHeight);
            list.Add(container);
        }

        return list;
    }

    /// <summary>
    /// Cleans the colors of a column: a color that is not a hex value or a color name is dropped, rules without a color
    /// are dropped, and colors that color nothing become <see langword="null"/>.
    /// </summary>
    /// <param name="colors">The colors received.</param>
    /// <returns>The cleaned colors, or <see langword="null"/> when they color nothing.</returns>
    public static ReportColumnColors Normalize(ReportColumnColors colors)
    {
        if (colors is null)
        {
            return null;
        }

        colors.HeaderColor = ReportColor.ToCssColor(colors.HeaderColor);
        colors.HeaderBackgroundColor = ReportColor.ToCssColor(colors.HeaderBackgroundColor);
        colors.Color = ReportColor.ToCssColor(colors.Color);
        colors.BackgroundColor = ReportColor.ToCssColor(colors.BackgroundColor);
        colors.Rules = (colors.Rules ?? [])
            .Where(rule => rule is not null)
            .Take(MaxColorRules)
            .ToList();

        foreach (var rule in colors.Rules)
        {
            rule.Color = ReportColor.ToCssColor(rule.Color);
            rule.Values = (rule.Values ?? []).Select(value => value ?? string.Empty).Take(50).ToList();
        }

        colors.Rules = colors.Rules.Where(rule => rule.Color is not null).ToList();

        if (colors.Scale is not null)
        {
            colors.Scale.LowColor = ReportColor.ToCssColor(colors.Scale.LowColor);
            colors.Scale.MidColor = ReportColor.ToCssColor(colors.Scale.MidColor);
            colors.Scale.HighColor = ReportColor.ToCssColor(colors.Scale.HighColor);

            if (colors.Scale.LowColor is null || colors.Scale.HighColor is null)
            {
                colors.Scale = null;
            }
        }

        var colorsNothing = colors.HeaderColor is null &&
            colors.HeaderBackgroundColor is null &&
            colors.Color is null &&
            colors.BackgroundColor is null &&
            colors.Scale is null &&
            colors.Rules.Count == 0;

        return colorsNothing ? null : colors;
    }

    /// <summary>
    /// Merges the joins that attach the same data set into one, so a design that ended up with two joins for a data set
    /// (the planner needs exactly one) still runs. The first join keeps its type; the matching column pairs of all of
    /// them are kept once each, and pairs with a missing column are dropped when a complete pair exists.
    /// </summary>
    /// <param name="joins">The joins.</param>
    /// <returns>One join per data set, in the order they first appear.</returns>
    public static List<ReportJoinDefinition> MergeJoins(IEnumerable<ReportJoinDefinition> joins)
    {
        var merged = new List<ReportJoinDefinition>();

        foreach (var group in (joins ?? []).Where(join => join is not null).GroupBy(join => join.Alias ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            var conditions = group
                .SelectMany(join => join.Conditions ?? [])
                .Where(condition => condition is not null)
                .ToList();
            var complete = conditions
                .Where(condition => !string.IsNullOrEmpty(condition.LeftField) && !string.IsNullOrEmpty(condition.RightField))
                .DistinctBy(condition => (condition.LeftField, condition.RightField))
                .ToList();

            first.Conditions = complete.Count > 0 ? complete : (first.Conditions ?? []).Where(condition => condition is not null).ToList();
            merged.Add(first);
        }

        return merged;
    }

    /// <summary>
    /// Trims text and limits its length.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The trimmed text, or <see langword="null"/> when it is empty.</returns>
    public static string Truncate(string value)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > MaxNameLength ? trimmed[..MaxNameLength] : trimmed;
    }

    /// <summary>
    /// Trims an identifier, such as a report's group, so an empty one means none.
    /// </summary>
    /// <param name="value">The identifier.</param>
    /// <returns>The trimmed identifier, or <see langword="null"/> when it is empty.</returns>
    public static string NormalizeId(string value)
    {
        var trimmed = value?.Trim();

        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
