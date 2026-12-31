using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Checkout.Tasks;

/// <summary>
/// Plays the payer's bank for the test payment provider: returns the cleared payments whose amount ends in
/// <see cref="TestCheckoutPaymentProvider.ReturnedCents"/>, the way a gateway's notice would days later.
/// </summary>
[BackgroundTask(
    Title = "Test payment returns",
    Schedule = "* * * * *",
    Description = "Returns the test payments whose amount says the payer's bank returns them.",
    LockTimeout = 1_000,
    LockExpiration = 60_000)]
public sealed class TestPaymentReturnBackgroundTask : IBackgroundTask
{
    private const int NewestPayments = 100;

    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(run => ReturnAsync(serviceProvider, run, cancellationToken));

    private static async Task ReturnAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var provider = serviceProvider.GetServices<ICheckoutPaymentProvider>().OfType<TestCheckoutPaymentProvider>().FirstOrDefault();

        if (provider is null)
        {
            return;
        }

        var resolution = serviceProvider.GetRequiredService<IPaymentResolutionService>();
        var cleared = await serviceProvider.GetRequiredService<IPaymentAttemptStore>().PageAsync(1, NewestPayments, new PaymentAttemptQuery
        {
            ProviderKey = TestCheckoutPaymentProvider.ProviderKey,
            State = PaymentAttemptState.Succeeded,
        }, cancellationToken);

        foreach (var attempt in cleared.Entries.Where(provider.IsReturnedByTheBank).ToArray())
        {
            var result = await resolution.ReturnedAsync(new PaymentResolutionContext
            {
                PaymentAttemptId = attempt.ItemId,
                ProviderKey = TestCheckoutPaymentProvider.ProviderKey,
                FailureKind = PaymentFailureKinds.Retryable,
                ReasonCode = "R01",
                Reason = "Insufficient funds",
            }, cancellationToken);

            // One that wasn't recorded is still a cleared payment, so the next run returns it again.
            if (result.IsHandled)
            {
                run.AddItems(1, "returned");
            }
        }
    }
}
