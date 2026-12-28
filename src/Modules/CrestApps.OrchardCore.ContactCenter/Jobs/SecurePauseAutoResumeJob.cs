using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Force-resumes recordings that have stayed paused past the tenant's maximum secure-pause window, so a
/// sensitive-data pause that was never explicitly resumed cannot silently suppress capture for the remainder of a
/// compliance-recorded call.
/// <para>
/// The pass is bounded by a hard wall-clock budget enforced through a linked
/// <see cref="System.Threading.CancellationTokenSource.CancelAfter(int)"/> that stays safely below the
/// distributed-lock expiration, so a slow pass cannot outlive its lock and let a second node begin an overlapping
/// resume pass. Work that does not fit in the budget is resumed on the following tick.
/// </para>
/// </summary>
public sealed class SecurePauseAutoResumeJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SecurePauseAutoResume";

    /// <summary>
    /// The distributed-lock expiration, in milliseconds. Set to twice the one-minute schedule so the lock is not
    /// released while a run is still in progress.
    /// </summary>
    private const int LockExpirationMilliseconds = 120_000;

    /// <summary>
    /// The maximum wall-clock duration of a single run, in milliseconds. Kept safely below
    /// <see cref="LockExpirationMilliseconds"/> so the run always finishes before the lock can expire.
    /// </summary>
    private const int MaxRunDurationMilliseconds = 90_000;

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMilliseconds(LockExpirationMilliseconds);

    /// <inheritdoc/>
    protected override string LockName => ContactCenterJobLocks.Recording;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => ContactCenterJobLocks.Timeout;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SecurePauseAutoResumeJob>("Contact center secure pause auto-resume");
        job.Description = LocalizationSource.Create<SecurePauseAutoResumeJob>("Resumes recordings paused past the configured maximum secure-pause window.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var autoResumeService = serviceProvider.GetRequiredService<ISecurePauseAutoResumeService>();
        var logger = serviceProvider.GetRequiredService<ILogger<SecurePauseAutoResumeJob>>();

        using var runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        runCts.CancelAfter(MaxRunDurationMilliseconds);
        var runToken = runCts.Token;

        try
        {
            var resumed = await autoResumeService.ResumeExpiredAsync(runToken);

            run.AddItems(resumed, "resumed");

            if (resumed > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Force-resumed {Count} recording(s) paused past the maximum secure-pause window.", resumed);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (runToken.IsCancellationRequested)
        {
            run.BudgetExceeded();

            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug(
                    "The secure-pause auto-resume run reached its {BudgetMilliseconds} ms time budget; deferring the remaining work to the next scheduled tick.",
                    MaxRunDurationMilliseconds);
            }
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while resuming recordings paused past the maximum secure-pause window.");
        }
    }
}
