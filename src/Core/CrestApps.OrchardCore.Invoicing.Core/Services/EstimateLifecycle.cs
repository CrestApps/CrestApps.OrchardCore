using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The rules of an estimate's life cycle that the Estimates pages and the AI tools both apply.
/// </summary>
public static class EstimateLifecycle
{
    /// <summary>
    /// Returns whether an estimate may still be changed or deleted: only while it is a draft. A sent estimate is
    /// canceled or revised instead.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns><see langword="true"/> for a draft.</returns>
    public static bool CanEdit(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        return estimate.Status == EstimateStatus.Draft;
    }
}
