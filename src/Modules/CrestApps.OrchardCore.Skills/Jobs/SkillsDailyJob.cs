using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Skills.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Skills.Jobs;

/// <summary>
/// Runs the daily skills check once per day in the site's time zone: certificate reminders and expiries, and
/// assignments that start or end that day. It wakes every hour and skips a day it already ran.
/// </summary>
public sealed class SkillsDailyJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SkillsDaily";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SkillsDailyJob>("Skills and certificates daily check");
        job.Description = LocalizationSource.Create<SkillsDailyJob>("Raises certificate reminders, marks certificates past their expiry date as expired, and updates the people whose skills start or end today.");
        job.Schedule = "5 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var clock = serviceProvider.GetRequiredService<IClock>();
        var site = await serviceProvider.GetRequiredService<ISiteService>().GetSiteSettingsAsync();
        var zone = clock.GetTimeZone(site.TimeZoneId);
        var today = DateOnly.FromDateTime(clock.ConvertToTimeZone(clock.UtcNow, zone).DateTime);
        var checkpoints = serviceProvider.GetRequiredService<SkillsDailyCheckpointStore>();

        if (await checkpoints.GetLastRunAsync(cancellationToken) >= today)
        {
            // The day was checked already; the job wakes every hour.
            run.Skip();

            return;
        }

        await serviceProvider.GetRequiredService<SkillsDailyCheck>().RunAsync(today, cancellationToken);
        await checkpoints.SetLastRunAsync(today, cancellationToken);
    }
}
