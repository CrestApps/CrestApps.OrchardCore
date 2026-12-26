using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.ExchangeRates.Core.Services;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ExchangeRates.Services;

/// <summary>
/// Fetches the day's rates from the provider the settings name, on the site's date. Does nothing without a provider.
/// </summary>
public sealed class ExchangeRateUpdateJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ExchangeRateUpdate";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ExchangeRateUpdateJob>("Exchange rate update");
        job.Description = LocalizationSource.Create<ExchangeRateUpdateJob>("Fetches the day's exchange rates from the provider chosen in the exchange rate settings.");
        job.Schedule = "20 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var localClock = serviceProvider.GetRequiredService<ILocalClock>();
        var today = DateOnly.FromDateTime((await localClock.GetLocalNowAsync()).DateTime);

        run.AddItems(await serviceProvider.GetRequiredService<ExchangeRateUpdater>().UpdateAsync(today, cancellationToken), "rates");
    }
}
