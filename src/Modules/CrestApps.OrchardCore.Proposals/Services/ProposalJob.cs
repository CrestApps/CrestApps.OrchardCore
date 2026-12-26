using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Finishes the conversions of signed proposals that were interrupted, failed, or waited for the master agreement.
/// </summary>
public sealed class ProposalJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Proposal";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(30);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ProposalJob>("Signed proposals");
        job.Description = LocalizationSource.Create<ProposalJob>("Turns signed proposals into agreements and invoices when that was interrupted, failed, or waited for another signature.");
        job.Schedule = "*/2 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<IProposalConversionService>().ConvertDueAsync(cancellationToken);
}
