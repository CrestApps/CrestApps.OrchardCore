using CrestApps.OrchardCore.ContentTransfer.Ledger;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The outcome of starting or changing a run.
/// </summary>
public sealed class MoodleRunResult
{
    /// <summary>
    /// Gets why it was refused, one of <see cref="MoodleRunErrors"/>, or <see langword="null"/>.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets what the refusal is about, such as how many questions have no answer.
    /// </summary>
    public string ErrorDetail { get; init; }

    /// <summary>
    /// Gets the run.
    /// </summary>
    public ImportRun Run { get; init; }

    /// <summary>
    /// Gets whether it was done.
    /// </summary>
    public bool Succeeded
        => Error is null;
}
