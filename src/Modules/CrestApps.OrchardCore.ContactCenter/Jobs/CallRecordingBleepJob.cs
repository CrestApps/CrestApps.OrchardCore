using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Bleeps the personal details customers said in the recordings of AI conversations kept without personal details.
/// </summary>
public sealed class CallRecordingBleepJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CallRecordingBleep";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CallRecordingBleepJob>("Call recording bleeping");
        job.Description = LocalizationSource.Create<CallRecordingBleepJob>("Covers the personal details customers said in AI call recordings with a tone, from the redacted transcript.");
        job.Schedule = "*/10 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<CallRecordingBleepJob>>();

        try
        {
            await serviceProvider.GetRequiredService<CallRecordingBleeper>().RunAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while bleeping call recordings.");
        }
    }
}
