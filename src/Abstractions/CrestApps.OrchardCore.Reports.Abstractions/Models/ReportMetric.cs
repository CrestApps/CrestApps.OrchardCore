namespace CrestApps.OrchardCore.Reports.Models;

/// <summary>
/// Represents a single headline metric shown as a card in a report metrics section.
/// </summary>
public sealed class ReportMetric
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReportMetric"/> class.
    /// </summary>
    public ReportMetric()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportMetric"/> class.
    /// </summary>
    /// <param name="label">The metric label.</param>
    /// <param name="value">The pre-formatted metric value.</param>
    /// <param name="hint">An optional secondary hint shown under the value.</param>
    public ReportMetric(string label, string value, string hint = null)
    {
        Label = label;
        Value = value;
        Hint = hint;
    }

    /// <summary>
    /// Gets or sets the metric label.
    /// </summary>
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets the pre-formatted metric value. Leave it <see langword="null"/> when there is nothing to measure,
    /// such as a rate over no records: the report page and the dashboard widget then show "No data" and leave out the
    /// <see cref="Hint"/>, and exports leave the value empty.
    /// </summary>
    public string Value { get; set; }

    /// <summary>
    /// Gets or sets an optional secondary hint shown under the value. It is not shown when the metric has no
    /// <see cref="Value"/>.
    /// </summary>
    public string Hint { get; set; }

    /// <summary>
    /// Gets or sets an optional explanation of what the metric measures, shown as a tooltip on an information icon
    /// beside the label in the browser. Exports leave it out.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets an optional link to the records behind the metric, such as the list it counts. The report page and
    /// the dashboard widget show the value as a link to it; exports leave it out.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Sets the link to the records behind the metric.
    /// </summary>
    /// <param name="url">The link, an application-relative (<c>~/</c>) or absolute path.</param>
    /// <returns>The metric.</returns>
    public ReportMetric WithUrl(string url)
    {
        Url = url;

        return this;
    }

    /// <summary>
    /// Sets the explanation of what the metric measures.
    /// </summary>
    /// <param name="description">The explanation, shown as a tooltip beside the label.</param>
    /// <returns>The metric.</returns>
    public ReportMetric WithDescription(string description)
    {
        Description = description;

        return this;
    }
}
