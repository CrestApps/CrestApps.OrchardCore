using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Releases a site that was bought with a promise to pay once what pays for it is paid: the transaction of the site's
/// obligation, or the last payment of the installment plan that replaced it. The provisioning job waiting for the payment
/// becomes due. When what pays for it is canceled or written off instead, the job is given up, so the name, prefix and hosts
/// held for it are free again.
/// </summary>
public sealed class TenantProvisioningPaymentReceivedHandler : TransactionEventHandlerBase
{
    private readonly TenantProvisioningPaymentRelease _release;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningPaymentReceivedHandler"/> class.
    /// </summary>
    /// <param name="release">The service that releases a site once it is paid for.</param>
    public TenantProvisioningPaymentReceivedHandler(TenantProvisioningPaymentRelease release)
    {
        _release = release;
    }

    /// <inheritdoc/>
    public override Task StatusChangedAsync(Transaction transaction, TransactionStatus previous, TransactionStatus current, CancellationToken cancellationToken = default)
    {
        if (transaction is null)
        {
            return Task.CompletedTask;
        }

        if (current == TransactionStatus.Paid)
        {
            return _release.ReleaseForPaymentAsync(transaction, cancellationToken);
        }

        if (current is TransactionStatus.Canceled or TransactionStatus.Abandoned && !string.IsNullOrEmpty(transaction.ItemId))
        {
            // Checked once this change is committed: an installment plan cancels the balance it replaces before the plan
            // itself is saved, and a check made now would give up a site the plan is about to pay for.
            var transactionId = transaction.ItemId;

            DeferredWork.Add("tenant_provisioning_unpayable", async scope =>
            {
                var transactions = scope.ServiceProvider.GetRequiredService<ITransactionStore>();

                if (await transactions.FindByIdAsync(transactionId) is { } changed)
                {
                    await scope.ServiceProvider.GetRequiredService<TenantProvisioningPaymentRelease>().AbandonUnpayableAsync(changed);
                }
            });
        }

        return Task.CompletedTask;
    }
}
