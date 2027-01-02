namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// A worker broke before its run was over.
/// </summary>
/// <param name="message">What happened.</param>
/// <param name="cost">What the run had cost by then, in US dollars.</param>
/// <param name="innerException">The cause, or <see langword="null"/>.</param>
public sealed class OfficeWorkerException(string message, decimal cost, Exception innerException = null) : Exception(message, innerException)
{
    /// <summary>
    /// Gets what the run had cost by then, in US dollars.
    /// </summary>
    public decimal Cost { get; } = cost;
}
