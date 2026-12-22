using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Says what an unpaid invoice's page has to tell about its payment: that one is being processed, or that the payer's bank
/// returned one. Both are read from the ledger, so the invoice keeps no copy.
/// </summary>
public sealed class InvoicePaymentStates
{
    private readonly ITransactionManager _transactions;
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoicePaymentStates"/> class.
    /// </summary>
    /// <param name="transactions">The ledger.</param>
    /// <param name="serviceProvider">The service provider the payments in flight are resolved from.</param>
    public InvoicePaymentStates(
        ITransactionManager transactions,
        IServiceProvider serviceProvider)
    {
        _transactions = transactions;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Gets the payment being processed for the invoice and the one its payer's bank returned, each
    /// <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<(PaymentAttempt InFlight, TransactionEvent Returned)> GetAsync(Invoice invoice, CancellationToken cancellationToken = default)
    {
        if (invoice is not { Status: InvoiceStatus.Open } || string.IsNullOrEmpty(invoice.TransactionId))
        {
            return (null, null);
        }

        var inFlight = _serviceProvider.GetService<IPaymentsInFlight>() is { } paymentsInFlight
            ? await paymentsInFlight.FindAsync(invoice.TransactionId, cancellationToken)
            : null;

        return (inFlight, (await _transactions.FindByIdAsync(invoice.TransactionId, cancellationToken))?.GetReturnedPayment());
    }

    /// <summary>
    /// Gets the identifiers of the invoices with a payment being processed.
    /// </summary>
    /// <param name="invoices">The invoices.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<ISet<string>> GetProcessingAsync(IEnumerable<Invoice> invoices, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoices);

        var open = invoices.Where(invoice => invoice.Status == InvoiceStatus.Open && !string.IsNullOrEmpty(invoice.TransactionId)).ToArray();

        if (open.Length == 0 || _serviceProvider.GetService<IPaymentsInFlight>() is not { } paymentsInFlight)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var inFlight = await paymentsInFlight.ListAsync(cancellationToken);

        return open
            .Where(invoice => inFlight.ContainsKey(invoice.TransactionId))
            .Select(invoice => invoice.ItemId)
            .ToHashSet(StringComparer.Ordinal);
    }
}
