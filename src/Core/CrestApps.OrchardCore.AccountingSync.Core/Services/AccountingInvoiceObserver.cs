using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Queues an invoice or a credit note for the accounting package when it is issued, and the void of an invoice when it
/// is voided or replaced, so the package's copy stops counting. The entry is queued after the request that changed the
/// document, which may still hold the invoice's lock and its unit of work.
/// </summary>
internal sealed class AccountingInvoiceObserver : IInvoiceObserver
{
    private readonly IAccountingSyncService _syncService;

    public AccountingInvoiceObserver(IAccountingSyncService syncService)
    {
        _syncService = syncService;
    }

    public Task IssuedAsync(Invoice invoice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var invoiceId = invoice.ItemId;

        return QueueAsync(service => service.ExportInvoiceAsync(invoiceId), cancellationToken);
    }

    public Task VoidedAsync(Invoice invoice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var invoiceId = invoice.ItemId;

        return QueueAsync(service => service.ExportInvoiceVoidAsync(invoiceId), cancellationToken);
    }

    public Task CreditNoteIssuedAsync(CreditNote creditNote, Invoice invoice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(creditNote);

        var creditNoteId = creditNote.ItemId;

        return QueueAsync(service => service.ExportCreditNoteAsync(creditNoteId), cancellationToken);
    }

    private async Task QueueAsync(Func<IAccountingSyncService, Task> queue, CancellationToken cancellationToken)
    {
        if (ShellScope.Current is null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await queue(_syncService);

            return;
        }

        ShellScope.AddDeferredTask(scope => queue(scope.ServiceProvider.GetRequiredService<IAccountingSyncService>()));
    }
}
