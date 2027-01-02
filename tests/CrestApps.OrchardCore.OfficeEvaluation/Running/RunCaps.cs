namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// How much a run may use. A run that needs more is stopped there and fails for its budget.
/// </summary>
/// <param name="ToolCalls">The most calls of tools and agents.</param>
/// <param name="ModelCalls">The most calls of the model.</param>
/// <param name="Tokens">The most tokens, in and out.</param>
/// <param name="Minutes">The longest time.</param>
/// <remarks>
/// The defaults only keep a run from going on forever. The caps of a score are three times the median of the passing runs of
/// the baseline.
/// </remarks>
public sealed record RunCaps(int ToolCalls = 150, int ModelCalls = 150, long Tokens = 3_000_000, double Minutes = 15);
