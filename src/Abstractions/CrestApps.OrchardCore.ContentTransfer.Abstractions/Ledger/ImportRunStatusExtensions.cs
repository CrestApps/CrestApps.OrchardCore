namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Questions about an <see cref="ImportRunStatus"/>.
/// </summary>
public static class ImportRunStatusExtensions
{
    /// <summary>
    /// Returns whether the run is over and can't go on.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <returns><see langword="true"/> for a completed or canceled run.</returns>
    public static bool IsEnded(this ImportRunStatus status)
        => status is ImportRunStatus.Completed or ImportRunStatus.Canceled;
}
