namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// The filters of a survey's results, as the results report offers them: which versions, a date range, a collector, a
/// context kind and test responses.
/// </summary>
public sealed class SurveyResultsFilter
{
    /// <summary>
    /// The version scope that reads the published version.
    /// </summary>
    public const string PublishedVersion = "published";

    /// <summary>
    /// The version scope that reads every version, joined by question id.
    /// </summary>
    public const string AllVersions = "all";

    /// <summary>
    /// Gets or sets the versions read: <see cref="PublishedVersion"/> (the default), <see cref="AllVersions"/>, or one
    /// version number. <see cref="VersionNumbers"/> wins when it is set.
    /// </summary>
    public string Version { get; set; }

    /// <summary>
    /// Gets or sets the numbers of the versions read, or empty to read <see cref="Version"/>.
    /// </summary>
    public IReadOnlyCollection<int> VersionNumbers { get; set; } = [];

    /// <summary>
    /// Gets or sets the start of the date range, in UTC, or <see langword="null"/>.
    /// </summary>
    public DateTime? FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of the date range (exclusive), in UTC, or <see langword="null"/>.
    /// </summary>
    public DateTime? ToUtc { get; set; }

    /// <summary>
    /// Gets or sets the collector, or <see langword="null"/> for every collector.
    /// </summary>
    public string CollectorId { get; set; }

    /// <summary>
    /// Gets or sets the kind of context, or <see langword="null"/> for every context.
    /// </summary>
    public string ContextKind { get; set; }

    /// <summary>
    /// Gets or sets whether test responses are read by the response queries. Answers are only ever those of completed,
    /// real responses.
    /// </summary>
    public bool IncludeTest { get; set; }
}
