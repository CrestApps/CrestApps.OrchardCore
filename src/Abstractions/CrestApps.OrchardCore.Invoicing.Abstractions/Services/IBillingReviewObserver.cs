using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Hears what billing review does, after it is saved, such as to start workflows.
/// </summary>
public interface IBillingReviewObserver
{
    /// <summary>
    /// Called after a review action changed items.
    /// </summary>
    /// <param name="action">The action, one of <see cref="BillableReviewActions"/>.</param>
    /// <param name="items">The items, as saved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnReviewedAsync(string action, IReadOnlyList<BillableItem> items, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a posting put items on draft invoices.
    /// </summary>
    /// <param name="result">What it did.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnPostedAsync(BillingPostResult result, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
