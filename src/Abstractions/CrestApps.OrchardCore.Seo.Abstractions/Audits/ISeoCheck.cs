using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// One rule of the page audit. Register it with <c>services.AddSeoCheck&lt;TCheck&gt;()</c>; a module adds checks for
/// its own content, such as a product's offer, in a startup that requires its feature.
/// </summary>
public interface ISeoCheck
{
    /// <summary>
    /// Gets the stable id of the check, such as <c>content.title-length</c>. Saved audits refer to it.
    /// </summary>
    string Id { get; }

    /// <summary>
    /// Gets the group the check is shown in.
    /// </summary>
    SeoCheckCategory Category { get; }

    /// <summary>
    /// Gets the lenses the check counts toward.
    /// </summary>
    SeoLens Lenses { get; }

    /// <summary>
    /// Gets how much the check weighs.
    /// </summary>
    SeoCheckSeverity Severity { get; }

    /// <summary>
    /// Gets the name of the standard or guideline the check comes from, such as <c>Lighthouse: document-title</c>.
    /// </summary>
    string Source { get; }

    /// <summary>
    /// Gets the URL of the standard or guideline, or <see langword="null"/>.
    /// </summary>
    string SourceUrl => null;

    /// <summary>
    /// Gets the short title of the check, in the user's language.
    /// </summary>
    LocalizedString Title { get; }

    /// <summary>
    /// Evaluates the check on a page.
    /// </summary>
    /// <param name="context">The page and what is known about it.</param>
    /// <returns>The result.</returns>
    ValueTask<SeoCheckResult> EvaluateAsync(SeoAuditContext context);
}

/// <summary>
/// The result of a check on a page.
/// </summary>
public sealed class SeoCheckResult
{
    /// <summary>
    /// The most evidence items a result keeps.
    /// </summary>
    public const int MaximumEvidence = 20;

    /// <summary>
    /// The most characters of an evidence item; longer items are cut and end with an ellipsis.
    /// </summary>
    public const int MaximumEvidenceLength = 300;

    /// <summary>
    /// Gets a new result of a check that does not apply.
    /// </summary>
    public static SeoCheckResult NotApplicable => new() { Status = SeoCheckStatus.NotApplicable };

    /// <summary>
    /// Gets or sets the outcome.
    /// </summary>
    public SeoCheckStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the credit, from 0 to 1. A passed check earns 1 and a failed one 0 unless it says otherwise.
    /// </summary>
    public double Score { get; set; }

    /// <summary>
    /// Gets or sets what was found, in the user's language.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets how to fix it, in the user's language.
    /// </summary>
    public string Recommendation { get; set; }

    /// <summary>
    /// Gets or sets the values found, such as the title or the headings, to show beside the result.
    /// </summary>
    public IList<string> Evidence { get; set; } = [];

    /// <summary>
    /// Creates a passed result.
    /// </summary>
    /// <param name="message">What was found.</param>
    /// <returns>The result.</returns>
    public static SeoCheckResult Pass(string message)
        => new() { Status = SeoCheckStatus.Passed, Score = 1, Message = message };

    /// <summary>
    /// Creates a result met in part.
    /// </summary>
    /// <param name="message">What was found.</param>
    /// <param name="recommendation">How to fix it.</param>
    /// <param name="score">The credit, from 0 to 1.</param>
    /// <returns>The result.</returns>
    public static SeoCheckResult Warn(string message, string recommendation, double score = 0.5)
        => new() { Status = SeoCheckStatus.Warning, Score = Math.Clamp(score, 0, 1), Message = message, Recommendation = recommendation };

    /// <summary>
    /// Creates a failed result.
    /// </summary>
    /// <param name="message">What was found.</param>
    /// <param name="recommendation">How to fix it.</param>
    /// <returns>The result.</returns>
    public static SeoCheckResult Fail(string message, string recommendation)
        => new() { Status = SeoCheckStatus.Failed, Score = 0, Message = message, Recommendation = recommendation };

    /// <summary>
    /// Adds values found to the result.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>The result.</returns>
    public SeoCheckResult WithEvidence(IEnumerable<string> values)
    {
        foreach (var value in values ?? [])
        {
            if (Evidence.Count >= MaximumEvidence)
            {
                break;
            }

            if (!string.IsNullOrWhiteSpace(value))
            {
                Evidence.Add(value.Length > MaximumEvidenceLength ? value[..(MaximumEvidenceLength - 1)] + "…" : value);
            }
        }

        return this;
    }
}
