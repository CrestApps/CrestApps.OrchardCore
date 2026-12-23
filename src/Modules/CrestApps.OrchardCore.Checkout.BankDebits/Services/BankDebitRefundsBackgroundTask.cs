using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Tells Checkout how the refunds of bank debits ended. It reads the credits themselves, so nothing is lost when the site
/// stops between a credit and its refund.
/// </summary>
[BackgroundTask(
    Title = "Bank debit refunds",
    Schedule = "*/5 * * * *",
    Description = "Records the refunds of bank debits as paid or failed once their credits settled or came back.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
internal sealed class BankDebitRefundsBackgroundTask : IBackgroundTask
{
    private const int PageSize = 100;

    /// <inheritdoc />
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var ids = new List<string>();

            // Collected before anything changes: a refund that ends leaves the pages.
            foreach (var status in new[] { RefundStatus.Pending, RefundStatus.Requested })
            {
                await CollectAsync(serviceProvider.GetRequiredService<IPaymentRefundStore>(), status, ids, cancellationToken);
            }

            var ended = 0;
            var logger = serviceProvider.GetRequiredService<ILogger<BankDebitRefundsBackgroundTask>>();

            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    // Each in a scope of its own, so one that fails keeps none of the others from being saved.
                    await ShellScope.UsingChildScopeAsync(async scope =>
                    {
                        if (await scope.ServiceProvider.GetRequiredService<BankDebitRefunds>().ReconcileAsync(id, cancellationToken))
                        {
                            ended++;
                        }
                    });
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "The outcome of the refund '{RefundId}' could not be recorded. It is tried again.", id);
                }
            }

            run.AddItems(ended, "ended");

            if (ended == 0)
            {
                run.Skip();
            }
        });

    private static async Task CollectAsync(IPaymentRefundStore refunds, RefundStatus status, List<string> ids, CancellationToken cancellationToken)
    {
        var query = new PaymentRefundQuery { ProviderKey = CheckoutBankDebitsConstants.ProviderKey, Status = status };

        for (var page = 1; ; page++)
        {
            var found = (await refunds.PageAsync(page, PageSize, query, cancellationToken)).Entries.ToArray();

            ids.AddRange(found.Select(refund => refund.ItemId));

            if (found.Length < PageSize)
            {
                return;
            }
        }
    }
}
