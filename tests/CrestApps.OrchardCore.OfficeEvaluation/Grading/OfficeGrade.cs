namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// The result of grading a run.
/// </summary>
/// <param name="Findings">What is wrong with it, the most serious first.</param>
public sealed record OfficeGrade(IReadOnlyList<Finding> Findings)
{
    /// <summary>
    /// Gets a value indicating whether the run is right.
    /// </summary>
    public bool Passed => Findings.Count == 0;

    /// <summary>
    /// Gets what the run failed for, or <see langword="null"/> when it passed.
    /// </summary>
    public FindingKind? Cause => Findings.Count == 0 ? null : Findings[0].Kind;

    /// <inheritdoc/>
    public override string ToString()
        => Passed ? "passed" : string.Join(Environment.NewLine, Findings.Select(finding => $"{finding.Kind}: {finding.Message}"));
}
