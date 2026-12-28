using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Recovers due provider commands so ambiguous or interrupted provider operations are resumed through the
/// durable provider-command state machine.
/// </summary>
public sealed class ProviderCommandRecoveryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ProviderCommandRecovery";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(30);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ProviderCommandRecoveryJob>("Contact center provider command recovery");
        job.Description = LocalizationSource.Create<ProviderCommandRecoveryJob>("Recovers due contact center provider commands for dispatch and reconciliation.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var workManager = serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>();
        using var workLease = workManager.TryEnter(ContactCenterConstants.Feature.Voice);

        if (workLease is null)
        {
            run.SkipForLease();

            return;
        }

        var processor = serviceProvider.GetRequiredService<IProviderCommandProcessor>();
        var logger = serviceProvider.GetRequiredService<ILogger<ProviderCommandRecoveryJob>>();

        try
        {
            await processor.RecoverDueAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(
                ex,
                "An error occurred while recovering Contact Center provider commands for feature {FeatureId}.",
                ContactCenterConstants.Feature.Voice);
        }
    }
}
