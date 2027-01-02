using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

/// <summary>
/// Starts the accounting workflows when an entry is done or given up, or a payment is recorded.
/// </summary>
internal sealed class AccountingSyncWorkflowObserver : IAccountingSyncObserver
{
    public Task CompletedAsync(AccountingSyncEntry entry, CancellationToken cancellationToken = default)
    {
        if (entry.Kind == AccountingSyncConstants.EntryKinds.Payment)
        {
            return Task.CompletedTask;
        }

        return TriggerAsync(nameof(AccountingDocumentExportedEvent), entry.ItemId, new Dictionary<string, object>
        {
            ["EntryId"] = entry.ItemId,
            ["Provider"] = entry.ProviderName,
            ["Kind"] = entry.Kind,
            ["LocalId"] = entry.LocalId,
            ["LocalNumber"] = entry.LocalNumber,
            ["ExternalId"] = entry.ExternalId,
            ["ExternalNumber"] = entry.ExternalNumber,
            ["Amount"] = entry.Amount,
            ["Currency"] = entry.Currency,
        });
    }

    public Task PaymentImportedAsync(AccountingSyncEntry entry, AccountingPayment payment, string invoiceId, decimal amount, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(AccountingPaymentImportedEvent), invoiceId, new Dictionary<string, object>
        {
            ["EntryId"] = entry.ItemId,
            ["Provider"] = entry.ProviderName,
            ["InvoiceId"] = invoiceId,
            ["PaymentId"] = payment.ExternalId,
            ["Reference"] = payment.Reference,
            ["Amount"] = amount,
            ["Currency"] = payment.Currency,
        });

    public Task FailedAsync(AccountingSyncEntry entry, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(AccountingSyncFailedEvent), entry.ItemId, new Dictionary<string, object>
        {
            ["EntryId"] = entry.ItemId,
            ["Provider"] = entry.ProviderName,
            ["Kind"] = entry.Kind,
            ["LocalId"] = entry.LocalId,
            ["LocalNumber"] = entry.LocalNumber,
            ["Error"] = entry.LastError,
        });

    private static Task TriggerAsync(string name, string correlationId, IDictionary<string, object> input)
    {
        if (ShellScope.Current is not null)
        {
            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, correlationId));
        }

        return Task.CompletedTask;
    }
}
