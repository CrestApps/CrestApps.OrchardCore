using CrestApps.Core.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// What people did and decided about everything that came from one Moodle site. It outlives the runs.
/// </summary>
public sealed class MoodleReview : CatalogItem
{
    /// <summary>
    /// Gets or sets the Moodle site.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets what was finished by hand.
    /// </summary>
    public IDictionary<string, MoodleReviewMark> Marks { get; set; } = new Dictionary<string, MoodleReviewMark>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the comparisons that were signed off, the oldest first.
    /// </summary>
    public IList<MoodleSignOff> SignOffs { get; set; } = [];

    /// <summary>
    /// Finds the signature under a comparison.
    /// </summary>
    /// <param name="runId">The comparison.</param>
    /// <returns>The signature, or <see langword="null"/>.</returns>
    public MoodleSignOff FindSignOff(string runId)
        => SignOffs.FirstOrDefault(signOff => signOff.RunId == runId);

    /// <summary>
    /// Finds who finished something.
    /// </summary>
    /// <param name="key">What was finished.</param>
    /// <returns>The mark, or <see langword="null"/>.</returns>
    public MoodleReviewMark FindMark(string key)
        => Marks.TryGetValue(key, out var mark) ? mark : null;
}
