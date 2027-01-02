using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Checkout.Jobs;

/// <summary>
/// Plays the payer's bank for the test payment provider: returns the cleared payments whose amount ends in
/// <see cref="TestCheckoutPaymentProvider.ReturnedCents"/>, the way a gateway's notice would days later.
/// </summary>
public sealed class TestPaymentReturnJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TestPaymentReturn";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

    private const int NewestPayments = 100;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TestPaymentReturnJob>("Test payment returns");
        job.Description = LocalizationSource.Create<TestPaymentReturnJob>("Returns the test payments whose amount says the payer's bank returns them.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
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
