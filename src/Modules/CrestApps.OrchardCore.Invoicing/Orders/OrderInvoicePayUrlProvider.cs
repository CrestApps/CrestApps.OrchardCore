using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Invoicing.Orders;

/// <summary>
/// Sends the payer of a draft order's invoice to the order's pay page, its one payment path.
/// </summary>
internal sealed class OrderInvoicePayUrlProvider : ITransactionPayUrlProvider
{
    private readonly IInvoiceStore _invoices;
    private readonly OrderDocumentBridge _bridge;

    public OrderInvoicePayUrlProvider(IInvoiceStore invoices, OrderDocumentBridge bridge)
    {
        _invoices = invoices;
        _bridge = bridge;
    }

    public async Task<string> GetPayUrlAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        if (!OrderDocumentBridge.IsPostedByInvoice(transaction) ||
            await InvoiceTransactionLink.FindInvoiceAsync(_invoices, transaction, cancellationToken) is not { } invoice ||
            !string.Equals(invoice.SourceType, InvoicingConstants.OrderReferenceType, StringComparison.Ordinal))
        {
            return null;
        }

        return await _bridge.GetOrderPayUrlAsync(invoice.SourceId, cancellationToken);
    }
}
