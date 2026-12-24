namespace CrestApps.OrchardCore.Reports.Designer;

/// <summary>
/// One choice of a filter whose choices are typed in the designer.
/// </summary>
public sealed class ReportFilterListItem
{
    /// <summary>
    /// Gets or sets the value the filter compares, written with the invariant culture.
    /// </summary>
    public string Value { get; set; }

    /// <summary>
    /// Gets or sets the text people see, or <see langword="null"/> to show the value.
    /// </summary>
    public string Text { get; set; }
}
