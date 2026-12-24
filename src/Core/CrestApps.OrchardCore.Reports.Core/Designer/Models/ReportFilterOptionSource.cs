namespace CrestApps.OrchardCore.Reports.Designer;

/// <summary>
/// Where a drop-down or multi-select filter takes its choices from: the values in the report's data, the rows of
/// another data set (a value field and a text field, like user ids shown by user name), or a typed list.
/// </summary>
public sealed class ReportFilterOptionSource
{
    /// <summary>
    /// Gets or sets where the choices come from.
    /// </summary>
    public ReportFilterOptionKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the technical name of the data source of the data set that lists the choices, when
    /// <see cref="Kind"/> is <see cref="ReportFilterOptionKind.DataSet"/>.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the technical name of the data set that lists the choices.
    /// </summary>
    public string DataSet { get; set; }

    /// <summary>
    /// Gets or sets the field of that data set holding the value the filter compares, such as a user id.
    /// </summary>
    public string ValueField { get; set; }

    /// <summary>
    /// Gets or sets the field of that data set holding the text people see, such as a user name, or
    /// <see langword="null"/> to show the value.
    /// </summary>
    public string TextField { get; set; }

    /// <summary>
    /// Gets or sets the choices typed in the designer, when <see cref="Kind"/> is <see cref="ReportFilterOptionKind.List"/>.
    /// </summary>
    public IList<ReportFilterListItem> Items { get; set; } = [];
}
