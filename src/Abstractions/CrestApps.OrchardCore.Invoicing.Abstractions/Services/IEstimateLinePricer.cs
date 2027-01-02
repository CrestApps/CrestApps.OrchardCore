using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Prices the lines of a draft estimate before its totals are worked out, such as a labor line priced by the rate cards
/// for its work role. Every pricer runs on every draft save and when the estimate is sent. Modules register
/// theirs with <see cref="EstimateLinePricerExtensions.AddEstimateLinePricer{TPricer}"/>.
/// </summary>
public interface IEstimateLinePricer
{
    /// <summary>
    /// Sets the price, and the cost when it knows it, of the lines of an estimate it prices. A line whose price was
    /// typed over the one it gave keeps the typed price.
    /// </summary>
    /// <param name="estimate">The draft estimate.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task PriceAsync(Estimate estimate, CancellationToken cancellationToken = default);
}
