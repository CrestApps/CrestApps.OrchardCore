using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Tells Checkout how the refunds of bank debits ended. It reads the credits themselves, so nothing is lost when the site
/// stops between a credit and its refund.
/// </summary>
internal sealed class BankDebitRefundsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "BankDebitRefunds";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    private const int PageSize = 100;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<BankDebitRefundsJob>("Bank debit refunds");
        job.Description = LocalizationSource.Create<BankDebitRefundsJob>("Records the refunds of bank debits as paid or failed once their credits settled or came back.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var ids = new List<string>();

        // Collected before anything changes: a refund that ends leaves the pages.
        foreach (var status in new[] { RefundStatus.Pending, RefundStatus.Requested })
        {
            await CollectAsync(serviceProvider.GetRequiredService<IPaymentRefundStore>(), status, ids, cancellationToken);
        }

        var ended = 0;
        var logger = serviceProvider.GetRequiredService<ILogger<BankDebitRefundsJob>>();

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
                run.ReportError(exception);
            }
        }

        run.AddItems(ended, "ended");

        if (ended == 0)
        {
            run.Skip();
        }
    }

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
