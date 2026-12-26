using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Customers.Jobs;

/// <summary>
/// Once a day, erases the personal data of guests who have not been back within the retention window, and removes
/// who placed guest orders older than the order window. Each run handles a batch, so a large backlog is worked off
/// over a few days.
/// </summary>
public sealed class CustomerRetentionJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CustomerRetention";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(30);

    internal const int BatchSize = 500;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CustomerRetentionJob>("Customer data retention");
        job.Description = LocalizationSource.Create<CustomerRetentionJob>("Erases inactive guests' personal data and anonymizes old guest orders, per Settings › Commerce › Customers.");
        job.Schedule = "30 3 * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<CustomerRetentionJob>>();

        try
        {
            var settings = await serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<CustomerPrivacySettings>();
            var now = serviceProvider.GetRequiredService<IClock>().UtcNow;

            var guests = await ExpireGuestsAsync(
                settings,
                now,
                serviceProvider.GetRequiredService<ICustomerStore>(),
                serviceProvider.GetRequiredService<ICustomerPrivacyService>(),
                cancellationToken);

            var orders = await AnonymizeGuestRecordsAsync(settings, now, serviceProvider.GetServices<IGuestRetentionHandler>(), cancellationToken);

            run.AddItems(guests, "guests_erased");
            run.AddItems(orders, "orders_anonymized");

            if ((guests > 0 || orders > 0) && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Customer data retention erased {GuestCount} inactive guests and anonymized {OrderCount} guest orders.", guests, orders);
            }
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while applying the customer data retention windows.");
        }
    }

    internal static async Task<int> ExpireGuestsAsync(CustomerPrivacySettings settings, DateTime now, ICustomerStore store, ICustomerPrivacyService privacy, CancellationToken cancellationToken)
    {
        if (settings.InactiveGuestMonths <= 0)
        {
            return 0;
        }

        // Merged guests are included: their orders moved to the account, and what remains is the guest's own record.
        var query = new CustomerQuery
        {
            HasAccount = false,
            LastActivityBefore = now.AddMonths(-settings.InactiveGuestMonths),
            NotAnonymized = true,
        };

        var count = 0;

        while (count < BatchSize)
        {
            // Each erased guest drops out of the query, so every page starts from the beginning again.
            var (_, customers) = await store.PageAsync(query, 0, Math.Min(50, BatchSize - count), cancellationToken);

            if (customers.Count == 0)
            {
                break;
            }

            foreach (var customer in customers)
            {
                await privacy.ExpireAsync(customer, cancellationToken);
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Anonymizes the guest records other modules keep (such as guest orders) once the retention window for guests'
    /// orders runs out, through each module's <see cref="IGuestRetentionHandler"/>.
    /// </summary>
    internal static async Task<int> AnonymizeGuestRecordsAsync(CustomerPrivacySettings settings, DateTime now, IEnumerable<IGuestRetentionHandler> handlers, CancellationToken cancellationToken)
    {
        if (settings.GuestOrderMonths <= 0)
        {
            return 0;
        }

        var createdBefore = now.AddMonths(-settings.GuestOrderMonths);
        var count = 0;

        foreach (var handler in handlers ?? [])
        {
            count += await handler.AnonymizeGuestRecordsAsync(createdBefore, BatchSize, cancellationToken);
        }

        return count;
    }
}
