using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Promotes due callbacks into outbound activities so the dialer or an agent can handle them.
/// </summary>
public sealed class CallbackDispatchJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CallbackDispatch";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CallbackDispatchJob>("Contact center callback dispatch");
        job.Description = LocalizationSource.Create<CallbackDispatchJob>("Promotes scheduled callbacks that have become due into outbound work.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var workManager = serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>();
        using var workLease = workManager.TryEnter(ContactCenterConstants.Feature.Dialer);

        if (workLease is null)
        {
            run.SkipForLease();

            return;
        }

        var callbackService = serviceProvider.GetRequiredService<ICallbackService>();
        var logger = serviceProvider.GetRequiredService<ILogger<CallbackDispatchJob>>();

        try
        {
            await callbackService.PromoteDueAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while promoting due callbacks.");
        }
    }
}
