namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// What a billing review action did.
/// </summary>
public sealed class BillingReviewResult
{
    /// <summary>
    /// Gets the ids of the items it changed.
    /// </summary>
    public List<string> Changed { get; } = [];

    /// <summary>
    /// Gets why items could not be changed.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets whether nothing failed.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
