namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// What the AI results tool asks of a survey's results: the filters of the results report, the statuses its response
/// counts cover, a comparison across the choices of one question and a trend over time.
/// </summary>
public sealed class SurveyResultsRequest
{
    /// <summary>
    /// Gets or sets whether a few written answers per question are given, as untrusted respondent text.
    /// </summary>
    public bool IncludeSamples { get; set; }

    /// <summary>
    /// Gets or sets the versions read: <c>published</c> (the default) or <c>all</c>. <see cref="VersionNumbers"/> wins.
    /// </summary>
    public string Version { get; set; }

    /// <summary>
    /// Gets or sets the numbers of the versions read, or empty.
    /// </summary>
    public IReadOnlyList<int> VersionNumbers { get; set; } = [];

    /// <summary>
    /// Gets or sets the collector, by id or name, or <see langword="null"/> for every collector.
    /// </summary>
    public string Collector { get; set; }

    /// <summary>
    /// Gets or sets the kind of context the responses were given in, or <see langword="null"/> for every context.
    /// </summary>
    public string Context { get; set; }

    /// <summary>
    /// Gets or sets the statuses the response counts cover: <c>completed</c>, <c>finished</c>, <c>all</c> (the default)
    /// or one status name.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets whether test responses are counted too.
    /// </summary>
    public bool IncludeTest { get; set; }

    /// <summary>
    /// Gets or sets the choice question, by name or id, whose choices the answers are compared across, or
    /// <see langword="null"/>.
    /// </summary>
    public string CrossTab { get; set; }

    /// <summary>
    /// Gets or sets the period of a trend (<c>day</c>, <c>week</c> or <c>month</c>), or <see langword="null"/> for no
    /// trend unless <see cref="TrendQuestion"/> is set.
    /// </summary>
    public string TrendPeriod { get; set; }

    /// <summary>
    /// Gets or sets the number question, by name or id, whose average the trend follows, or <see langword="null"/> to
    /// follow the completed responses.
    /// </summary>
    public string TrendQuestion { get; set; }

    /// <summary>
    /// Gets or sets one of the survey's own user audiences whose participation is counted, or <see langword="null"/>.
    /// </summary>
    public string Audience { get; set; }

    /// <summary>
    /// Gets whether a trend is asked for.
    /// </summary>
    public bool WantsTrend
        => !string.IsNullOrWhiteSpace(TrendPeriod) || !string.IsNullOrWhiteSpace(TrendQuestion);
}
