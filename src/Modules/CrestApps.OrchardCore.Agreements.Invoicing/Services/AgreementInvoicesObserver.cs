using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Looks at an agreement's billing again when one of its invoices is issued by someone, is paid, falls overdue, or is
/// voided, credited or written off. It waits for the invoice to be saved; what it misses, the hourly run finds.
/// </summary>
internal sealed class AgreementInvoicesObserver : IInvoiceObserver
{
    /// <inheritdoc/>
    public Task IssuedAsync(Invoice invoice, CancellationToken cancellationToken = default)
        => AgreementsOf(invoice).All(AgreementBillingService.IsBilling) ? Task.CompletedTask : LookAgain(invoice);

    /// <inheritdoc/>
    public Task PaidAsync(Invoice invoice, CancellationToken cancellationToken = default)
        => LookAgain(invoice);

    /// <inheritdoc/>
    public Task OverdueAsync(Invoice invoice, CancellationToken cancellationToken = default)
        => LookAgain(invoice);

    /// <inheritdoc/>
    public Task VoidedAsync(Invoice invoice, CancellationToken cancellationToken = default)
        => LookAgain(invoice);

    /// <inheritdoc/>
    public Task WrittenOffAsync(Invoice invoice, CancellationToken cancellationToken = default)
        => LookAgain(invoice);

    /// <inheritdoc/>
    public Task ReinstatedAsync(Invoice invoice, CancellationToken cancellationToken = default)
        => LookAgain(invoice);

    /// <inheritdoc/>
    public Task CreditNoteIssuedAsync(CreditNote creditNote, Invoice invoice, CancellationToken cancellationToken = default)
        => LookAgain(invoice);

    /// <summary>
    /// Lists the agreements an invoice bills.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>The agreements' ids.</returns>
    public static IReadOnlyList<string> AgreementsOf(Invoice invoice)
        => [.. (invoice?.Lines ?? [])
            .Where(line => line.SourceType == AgreementsConstants.RecordKind && line.SourceId?.Contains('|', StringComparison.Ordinal) == true)
            .Select(line => line.SourceId[..line.SourceId.IndexOf('|', StringComparison.Ordinal)])
            .Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Has the billing of the agreements an invoice bills brought up to date once this unit of work is saved.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>A task.</returns>
    public static Task LookAgain(Invoice invoice)
    {
        if (AgreementsOf(invoice).Count > 0)
        {
            LookAgain(_ => Task.FromResult(invoice));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Has the billing of the agreements an invoice bills brought up to date once this unit of work is saved. The invoice is
    /// found only then, for work that may be changing that invoice itself.
    /// </summary>
    /// <param name="find">Finds the invoice.</param>
    public static void LookAgain(Func<IServiceProvider, Task<Invoice>> find)
    {
        if (ShellScope.Current is null)
        {
            return;
        }

        DeferredWork.Add("agreements.billing", async scope =>
        {
            var services = scope.ServiceProvider;
            var invoice = await find(services);

            foreach (var id in AgreementsOf(invoice))
            {
                await services.GetRequiredService<AgreementBillingPayments>().ReopenAsync(id, invoice.ItemId, CancellationToken.None);
                await services.GetRequiredService<IAgreementBillingService>().SyncAsync(id);
            }
        });
    }
}
