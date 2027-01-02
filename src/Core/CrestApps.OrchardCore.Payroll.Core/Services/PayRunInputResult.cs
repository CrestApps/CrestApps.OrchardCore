namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// What came of adding or removing an input of a pay run.
/// </summary>
public sealed class PayRunInputResult
{
    /// <summary>
    /// Gets why nothing was changed, or <see langword="null"/> when it was.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets a value indicating whether the change is saved and the run could not be calculated again, for the reasons in
    /// <see cref="Warnings"/>. It can't be paid before it is.
    /// </summary>
    public bool NeedsCalculation { get; init; }

    /// <summary>
    /// Gets what the new calculation reported, when the run was calculated again.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
