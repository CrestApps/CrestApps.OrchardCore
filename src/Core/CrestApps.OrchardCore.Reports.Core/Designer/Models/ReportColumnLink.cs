namespace CrestApps.OrchardCore.Reports.Designer;

/// <summary>
/// Turns the cells of a column into links, like a URL action: the address and the text are templates filled from the
/// row. <c>{value}</c> stands for the cell's own value, and <c>{columnId}</c> for the value of another column of the
/// same row, hidden or not, such as <c>/Admin/Contents/ContentItems/{orderId}/Edit</c> or <c>mailto:{value}</c>.
/// </summary>
public sealed class ReportColumnLink
{
    /// <summary>
    /// Gets or sets the address the link opens. Values placed in it are URL-encoded, except when the whole address is
    /// one placeholder, which takes the address from the data. Only site paths and <c>http</c>, <c>https</c>,
    /// <c>mailto</c> and <c>tel</c> addresses are rendered; any other address leaves the cell as text.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the text the link shows, with the same placeholders filled with the values as the report shows
    /// them, or <see langword="null"/> to show the cell's value.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the link opens in a new browser tab.
    /// </summary>
    public bool OpenInNewTab { get; set; }
}
