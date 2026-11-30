namespace CrestApps.OrchardCore.Reports.Designer;

/// <summary>
/// Identifies where a drop-down or multi-select filter takes its choices from.
/// </summary>
public enum ReportFilterOptionKind
{
    /// <summary>
    /// The values found in the filtered field of the report's own data.
    /// </summary>
    Data,

    /// <summary>
    /// The rows of another data set, such as the users or the content items of a type: one field is the value the
    /// filter compares and another is the text people see.
    /// </summary>
    DataSet,

    /// <summary>
    /// A list of values and texts typed in the designer.
    /// </summary>
    List,
}
