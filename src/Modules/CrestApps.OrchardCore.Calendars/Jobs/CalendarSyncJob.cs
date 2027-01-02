using CrestApps.OrchardCore.Calendars.Core.External;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Calendars.Jobs;

/// <summary>
/// Synchronizes subscribed calendars with their external calendars when they are due. Each calendar runs in its own scope, so a
/// provider that fails or a save that conflicts affects only that calendar.
/// </summary>
public sealed class CalendarSyncJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CalendarSync";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CalendarSyncJob>("External calendar synchronization");
        job.Description = LocalizationSource.Create<CalendarSyncJob>("Keeps subscribed calendars in step with their external calendars.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var calendarIds = await serviceProvider.GetRequiredService<CalendarSyncService>().ListDueAsync(cancellationToken);
        var logger = serviceProvider.GetRequiredService<ILogger<CalendarSyncJob>>();

        if (calendarIds.Count == 0)
        {
            run.Skip();

            return;
        }

        foreach (var calendarId in calendarIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The synchronization records its own failure on the subscription and returns nothing; a calendar
            // deleted since it was listed is skipped, not failed.
            var result = "failed";

            try
            {
                await ShellScope.UsingChildScopeAsync(async scope =>
                {
                    var calendar = await scope.ServiceProvider.GetRequiredService<ICalendarService>().FindByIdAsync(calendarId, cancellationToken);

                    if (calendar is null)
                    {
                        result = "skipped";

                        return;
                    }

                    if (await scope.ServiceProvider.GetRequiredService<CalendarSyncService>().SyncAsync(calendar, cancellationToken) is not null)
                    {
                        result = "synced";
                    }
                });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                run.ReportError(ex);
                logger.LogError(ex, "Synchronizing the calendar '{CalendarId}' with its external calendar failed.", calendarId);
            }

            run.AddItems(1, result);
        }
    }
}
