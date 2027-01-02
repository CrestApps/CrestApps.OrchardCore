using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Learning.Certifications.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Certifications.Jobs;

/// <summary>
/// Opens renewals whose window has come and issues the certificates whose completion event was lost.
/// </summary>
public sealed class CertificationUpkeepJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CertificationUpkeep";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CertificationUpkeepJob>("Learning certification upkeep");
        job.Description = LocalizationSource.Create<CertificationUpkeepJob>("Opens certification renewals whose window has come, and issues certificates that a lost completion event missed.");
        job.Schedule = "25 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        await serviceProvider.GetRequiredService<CertificationUpkeep>().RunAsync(cancellationToken);
    }
}
