using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Bookings.Jobs;

/// <summary>
/// Every five minutes: gives back the dates of unpaid orders whose hold ran out, passes waitlist offers that ended to
/// the next people waiting, and charges the booking balances that are due to the cards their deposits were paid with.
/// </summary>
public sealed class BookingsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Bookings";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    protected override string LockName => CheckoutJobLocks.PaidOrders;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => CheckoutJobLocks.Timeout;

    private const int BatchSize = 50;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<BookingsJob>("Booking holds and balances");
        job.Description = LocalizationSource.Create<BookingsJob>("Gives back the dates of unpaid bookings whose hold ended, passes ended waitlist offers on, and charges booking balances that are due.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var bookings = serviceProvider.GetRequiredService<BookingService>();
        var balances = serviceProvider.GetRequiredService<IBookingBalanceStore>();
        var charger = serviceProvider.GetRequiredService<BookingBalanceCharger>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var logger = serviceProvider.GetRequiredService<ILogger<BookingsJob>>();

        run.AddItems(await bookings.ReleaseExpiredAsync(BatchSize, cancellationToken), "released");

        try
        {
            run.AddItems(await serviceProvider.GetRequiredService<BookingWaitlistService>().SweepAsync(BatchSize, cancellationToken), "offers ended");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
            logger.LogError(ex, "The booking waitlists couldn't be gone through.");
            run.ReportError(ex);
        }

        foreach (var balance in await balances.ListDueAsync(clock.UtcNow, BatchSize, cancellationToken))
        {
            try
            {
                // The saved card charge service charges the balances; one whose invoice carries no charge yet is handed
                // to it, and one paid or canceled meanwhile is settled.
                if (await charger.AdoptAsync(balance, cancellationToken))
                {
                    run.AddItems(1, "adopted");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                logger.LogError(ex, "The balance of order '{OrderNumber}' couldn't be charged.", balance.OrderNumber);
                run.ReportError(ex);
            }
        }
    }
}
