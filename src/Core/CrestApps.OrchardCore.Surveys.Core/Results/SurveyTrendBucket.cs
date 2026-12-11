namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// One period of a trend: its first local day and the values that fell in it.
/// </summary>
public sealed class SurveyTrendBucket
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyTrendBucket"/> class.
    /// </summary>
    /// <param name="start">The first local day of the period.</param>
    /// <param name="values">The values.</param>
    public SurveyTrendBucket(DateTime start, IReadOnlyList<decimal> values)
    {
        Start = start;
        Values = values ?? [];
    }

    /// <summary>
    /// Gets the first local day of the period.
    /// </summary>
    public DateTime Start { get; }

    /// <summary>
    /// Gets the values that fell in the period.
    /// </summary>
    public IReadOnlyList<decimal> Values { get; }

    /// <summary>
    /// Gets how many values fell in the period.
    /// </summary>
    public int Count => Values.Count;

    /// <summary>
    /// Gets the average of the values, or <see langword="null"/> when there are none.
    /// </summary>
    public decimal? Average => Values.Count == 0 ? null : Values.Average();
}
