using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Finds what an estimate was invoiced on.
/// </summary>
public static class EstimateInvoiceExtensions
{
    /// <summary>
    /// Whether an invoice of the estimate still counts: one that is there and not void.
    /// </summary>
    /// <param name="invoices">The invoices.</param>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    public static async Task<bool> HasInvoiceAsync(this IInvoiceManager invoices, Estimate estimate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoices);
        ArgumentNullException.ThrowIfNull(estimate);

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await invoices.FindByIdAsync(invoiceId, cancellationToken) is { Status: not InvoiceStatus.Void })
            {
                return true;
            }
        }

        return false;
    }
}
