using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Revalidates active provider-backed interactions against the telephony server so restarts and missed
/// live events do not leave queued voice work out of sync.
/// </summary>
public sealed class ProviderCallStateReconciliationJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ProviderCallStateReconciliation";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ProviderCallStateReconciliationJob>("Contact center provider call reconciliation");
        job.Description = LocalizationSource.Create<ProviderCallStateReconciliationJob>("Reconciles active contact center voice interactions against current provider call state.");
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

        var participant = serviceProvider.GetRequiredService<ContactCenterVoiceLifecycleParticipant>();
        var logger = serviceProvider.GetRequiredService<ILogger<ProviderCallStateReconciliationJob>>();

        try
        {
            await participant.ReconcileProviderStateAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while reconciling Contact Center provider call state.");
        }
    }
}
