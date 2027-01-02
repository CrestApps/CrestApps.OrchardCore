using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Reports.Designer.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Reports.Designer.Jobs;

/// <summary>
/// Refreshes the stored result of every scheduled report view that is due. Each view is refreshed in its own shell
/// scope, so a view that fails, even in a way that breaks its database session, never stops the others.
/// </summary>
public sealed class ReportViewSnapshotJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ReportViewSnapshot";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromHours(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ReportViewSnapshotJob>("Report view refresh");
        job.Description = LocalizationSource.Create<ReportViewSnapshotJob>("Refreshes the stored results of scheduled report views that are due.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);

        return SweepAsync(serviceProvider, run, cancellationToken);
    }

    private static async Task SweepAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<ReportViewSnapshotJob>>();
        using var activity = ReportTelemetry.Start("report.view.sweep");
        IReadOnlyList<string> due;

        try
        {
            due = await serviceProvider.GetRequiredService<ReportViewSnapshotRefresher>().ListDueAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(exception, "The report views that are due for a refresh could not be listed.");
            }

            CrestAppsOrchardCoreTelemetry.RecordException(activity, exception);
            run.ReportError(exception);

            return;
        }

        activity?.SetTag("crestapps.report.views.due", due.Count);

        if (due.Count == 0)
        {
            run.Skip();

            return;
        }

        var refreshed = 0;
        var failed = 0;
        var skipped = 0;

        try
        {
            foreach (var viewId in due)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                try
                {
                    ReportViewRefreshStatus? status = null;

                    using (logger.BeginScope(new Dictionary<string, object> { ["ReportViewId"] = viewId }))
                    {
                        await InScopeAsync(serviceProvider, async scoped => status = (await scoped
                            .GetRequiredService<ReportViewSnapshotRefresher>()
                            .RefreshAsync(viewId, onlyWhenDue: true, cancellationToken)).Status);
                    }

                    switch (status)
                    {
                        case ReportViewRefreshStatus.Refreshed:
                            refreshed++;
                            break;

                        case ReportViewRefreshStatus.Failed:
                            // The refresher logged it, and the view has the reason.
                            failed++;
                            run.ReportError();
                            break;

                        default:
                            skipped++;
                            break;
                    }
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    failed++;
                    run.ReportError(exception);

                    if (logger.IsEnabled(LogLevel.Warning))
                    {
                        logger.LogWarning(exception, "The report view '{ViewId}' could not be refreshed.", viewId);
                    }
                }
            }
        }
        finally
        {
            run.AddItems(refreshed, "refreshed");
            run.AddItems(failed, "failed");
            run.AddItems(skipped, "skipped");
            activity?.SetTag("crestapps.report.views.refreshed", refreshed);
            activity?.SetTag("crestapps.report.views.failed", failed);
            activity?.SetTag("crestapps.report.views.skipped", skipped);
        }
    }

    private static async Task InScopeAsync(IServiceProvider serviceProvider, Func<IServiceProvider, Task> operation)
    {
        if (ShellScope.Current is null)
        {
            await using var scope = serviceProvider.CreateAsyncScope();

            await operation(scope.ServiceProvider);

            return;
        }

        await ShellScope.UsingChildScopeAsync(scope => operation(scope.ServiceProvider));
    }
}
