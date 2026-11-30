using OrchardCore.DataSources;
using OrchardCore.DataSources.Operations;
namespace CrestApps.OrchardCore.Reports.Designer;

/// <summary>
/// One column of a designed query's result. A column is a measure when it aggregates its field or shows an aggregate
/// calculated field; otherwise it is a dimension the result is grouped by.
/// </summary>
public sealed class ReportColumnDefinition
{
    /// <summary>
    /// Gets or sets the identifier of the column, unique within the query. Sorts, result filters, and visuals refer to
    /// columns by this identifier, and a view exposes each column as a field with this name.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the key of the field shown: <c>alias.Field</c> for a data set field, or the name of a calculated
    /// field.
    /// </summary>
    public string Field { get; set; }

    /// <summary>
    /// Gets or sets the column header. When empty, the field label is used.
    /// </summary>
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets the aggregate applied to the field.
    /// </summary>
    public DataAggregate Aggregate { get; set; }

    /// <summary>
    /// Gets or sets the transform applied to each value before grouping and aggregating.
    /// </summary>
    public DataFieldTransform Transform { get; set; }

    /// <summary>
    /// Gets or sets the .NET format string used to display values (for example <c>N2</c>, <c>C2</c>, <c>P1</c>, or
    /// <c>yyyy-MM-dd</c>). When empty, a format suited to the data type is used.
    /// </summary>
    public string Format { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the column is hidden from the table. A hidden column still groups the
    /// result and can feed charts and filters.
    /// </summary>
    public bool Hidden { get; set; }

    /// <summary>
    /// Gets or sets the shelf the column is placed on. Once a dimension is on the <see cref="ReportColumnShelf.Rows"/>
    /// shelf, the report's table is a cross-tab: the Rows dimensions down the side, the Columns dimensions across the
    /// top, and the measures in the cells.
    /// </summary>
    public ReportColumnShelf Shelf { get; set; }

    /// <summary>
    /// Gets or sets how the column is colored in tables, or <see langword="null"/> to use the default colors.
    /// </summary>
    public ReportColumnColors Colors { get; set; }

    /// <summary>
    /// Gets or sets how a measure column shows its values: as they are, or as a quick table calculation over the values
    /// each table, cross-tab or chart shows, such as a percent of total or a running total. Totals rows show the plain
    /// total.
    /// </summary>
    public ReportShowAs ShowAs { get; set; }

    /// <summary>
    /// Gets or sets which values the calculation of <see cref="ShowAs"/> is computed along.
    /// </summary>
    public ReportShowAsDirection ShowAsDirection { get; set; }

    /// <summary>
    /// Gets or sets how the column's cells link somewhere, such as a record's page or an email address, or
    /// <see langword="null"/> when they show plain values.
    /// </summary>
    public ReportColumnLink Link { get; set; }
}
