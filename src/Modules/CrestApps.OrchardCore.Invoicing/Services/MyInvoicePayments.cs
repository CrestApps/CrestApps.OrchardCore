using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Starts paying a customer's own invoices in one checkout, as the Pay button of My invoices does: only invoices the
/// customer may see and still owes are paid, and an order's invoice is paid through its order's own checkout, so the
/// order hears of it. The My invoices page and the <c>payMyInvoices</c> AI tool both start payments through it.
/// </summary>
internal static class MyInvoicePayments
{
    /// <summary>
    /// Starts paying the chosen invoices.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="userId">The id of the signed-in customer.</param>
    /// <param name="invoiceIds">The ids of the invoices chosen.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was started.</returns>
    public static async Task<MyInvoicePaymentStart> StartAsync(IServiceProvider services, string userId, IEnumerable<string> invoiceIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        var invoices = services.GetRequiredService<IInvoiceManager>();
        var visibility = services.GetRequiredService<IInvoiceVisibilityService>();
        var availability = services.GetRequiredService<InvoiceLedgerAvailability>();
        var start = new MyInvoicePaymentStart();
        var transactionIds = new List<string>();

        foreach (var itemId in (invoiceIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            var invoice = await invoices.FindByIdAsync(itemId, cancellationToken);

            // Only what the customer may see and still owes is paid; anything else is left out, never refused loudly.
            if (await availability.CanPayAsync(invoice, cancellationToken) &&
                await visibility.CanViewAsync(invoice, userId, cancellationToken))
            {
                // An order's invoice is paid through the order's own checkout, so the order hears of it.
                if (await GetOwnPayUrlAsync(services, invoice, cancellationToken) is { } payUrl)
                {
                    start.PaidElsewhere.Add((invoice, payUrl));

                    continue;
                }

                start.Paying.Add(invoice);
                transactionIds.Add(invoice.TransactionId);
            }
        }

        if (transactionIds.Count == 0)
        {
            return start;
        }

        if (services.GetService<ICheckoutEngine>() is not { } engine)
        {
            start.CheckoutUnavailable = true;

            return start;
        }

        var request = new StartCheckoutRequest { ReferenceType = TransactionsConstants.ReferenceTypes.Transaction };

        if (transactionIds.Count == 1)
        {
            request.ReferenceId = transactionIds[0];
        }
        else
        {
            foreach (var transactionId in transactionIds)
            {
                request.References.Add(new CheckoutReference { ReferenceType = TransactionsConstants.ReferenceTypes.Transaction, ReferenceId = transactionId });
            }
        }

        try
        {
            start.Session = await engine.StartAsync(request, cancellationToken);
        }
        catch (CheckoutRejectedException ex)
        {
            foreach (var error in ex.Errors)
            {
                start.Errors.Add(error);
            }
        }

        return start;
    }

    /// <summary>
    /// Gets the page of its own an invoice's transaction is paid through, such as its order's checkout, or none.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="invoice">The invoice.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page's address, or <see langword="null"/>.</returns>
    public static async Task<string> GetOwnPayUrlAsync(IServiceProvider services, Invoice invoice, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(invoice?.TransactionId) ||
            await services.GetRequiredService<ITransactionManager>().FindByIdAsync(invoice.TransactionId, cancellationToken) is not { } transaction)
        {
            return null;
        }

        foreach (var provider in services.GetServices<ITransactionPayUrlProvider>())
        {
            if (await provider.GetPayUrlAsync(transaction, cancellationToken) is { Length: > 0 } url)
            {
                return url;
            }
        }

        return null;
    }
}

/// <summary>
/// What starting a payment of a customer's invoices did.
/// </summary>
internal sealed class MyInvoicePaymentStart
{
    /// <summary>
    /// Gets the invoices paid in the checkout started.
    /// </summary>
    public List<Invoice> Paying { get; } = [];

    /// <summary>
    /// Gets the invoices paid through a page of their own, such as their order's checkout, with that page.
    /// </summary>
    public List<(Invoice Invoice, string PayUrl)> PaidElsewhere { get; } = [];

    /// <summary>
    /// Gets or sets the checkout started, or <see langword="null"/>.
    /// </summary>
    public CheckoutSession Session { get; set; }

    /// <summary>
    /// Gets or sets whether paying online is not available on the site.
    /// </summary>
    public bool CheckoutUnavailable { get; set; }

    /// <summary>
    /// Gets why the checkout refused to start.
    /// </summary>
    public List<string> Errors { get; } = [];
}
