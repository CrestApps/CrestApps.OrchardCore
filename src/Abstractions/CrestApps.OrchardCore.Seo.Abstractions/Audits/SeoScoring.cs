namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// Turns check results into lens scores and grades: each lens is the weighted share of the credit its checks earned,
/// and a failed critical check caps the lenses it serves at 40.
/// </summary>
public static class SeoScoring
{
    /// <summary>
    /// The highest score of a lens with a failed critical check.
    /// </summary>
    public const int CriticalCap = 40;

    /// <summary>
    /// The lenses, in the order they are shown.
    /// </summary>
    public static readonly IReadOnlyList<SeoLens> Lenses = [SeoLens.Seo, SeoLens.Aeo, SeoLens.Geo, SeoLens.Aio, SeoLens.Llmo];

    /// <summary>
    /// Gets the weight of a severity.
    /// </summary>
    /// <param name="severity">The severity.</param>
    /// <returns>The weight.</returns>
    public static double GetWeight(SeoCheckSeverity severity)
        => severity switch
        {
            SeoCheckSeverity.Critical => 10,
            SeoCheckSeverity.Major => 5,
            SeoCheckSeverity.Minor => 2,
            _ => 0.5,
        };

    /// <summary>
    /// Scores one lens.
    /// </summary>
    /// <param name="lens">The lens.</param>
    /// <param name="results">The results, with the lenses and severity of their checks.</param>
    /// <returns>The score from 0 to 100, or <see langword="null"/> when no check of the lens applies.</returns>
    public static int? Score(SeoLens lens, IEnumerable<(SeoLens Lenses, SeoCheckSeverity Severity, SeoCheckResult Result)> results)
    {
        double earned = 0;
        double possible = 0;
        var criticalFailed = false;

        foreach (var (lenses, severity, result) in results)
        {
            if ((lenses & lens) == 0 || result is null || result.Status == SeoCheckStatus.NotApplicable)
            {
                continue;
            }

            var weight = GetWeight(severity);

            possible += weight;
            earned += weight * Math.Clamp(result.Score, 0, 1);

            if (severity == SeoCheckSeverity.Critical && result.Status == SeoCheckStatus.Failed)
            {
                criticalFailed = true;
            }
        }

        if (possible <= 0)
        {
            return null;
        }

        var score = (int)Math.Round(100 * earned / possible, MidpointRounding.AwayFromZero);

        return criticalFailed ? Math.Min(score, CriticalCap) : score;
    }

    /// <summary>
    /// Gets the grade of a score: A from 90, B from 75, C from 60, D from 40, F below.
    /// </summary>
    /// <param name="score">The score from 0 to 100.</param>
    /// <returns>The grade letter.</returns>
    public static string Grade(int? score)
        => score switch
        {
            null => null,
            >= 90 => "A",
            >= 75 => "B",
            >= 60 => "C",
            >= 40 => "D",
            _ => "F",
        };
}
