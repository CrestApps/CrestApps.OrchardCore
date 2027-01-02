using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Finds the check of a campaign, and those past their time.
/// </summary>
public sealed class OutboundPreviewIndex : MapIndex
{
    /// <summary>
    /// The most characters of a campaign's key.
    /// </summary>
    public const int SubjectKeyLength = 200;

    /// <summary>
    /// Gets or sets the id of the check.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the campaign: its kind and its id.
    /// </summary>
    public string SubjectKey { get; set; }

    /// <summary>
    /// Gets or sets when the check was asked for (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Returns the key of a campaign.
    /// </summary>
    /// <param name="sourceKey">The kind of campaign.</param>
    /// <param name="subjectId">The id of the campaign.</param>
    public static string GetSubjectKey(string sourceKey, string subjectId)
        => $"{sourceKey}:{subjectId}";
}
