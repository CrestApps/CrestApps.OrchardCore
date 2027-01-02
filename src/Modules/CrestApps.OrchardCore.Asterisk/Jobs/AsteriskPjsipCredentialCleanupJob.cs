using CrestApps.OrchardCore.Asterisk.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Asterisk.Jobs;

/// <summary>
/// Periodically reclaims expired browser SIP credentials so orphaned PJSIP realtime rows do not
/// accumulate in the Asterisk realtime store once their issued lifetime has elapsed. The sweep is a
/// no-op for tenants that have not issued any browser credentials.
/// </summary>
public sealed class AsteriskPjsipCredentialCleanupJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AsteriskPjsipCredentialCleanup";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AsteriskPjsipCredentialCleanupJob>("Asterisk browser SIP credential cleanup");
        job.Description = LocalizationSource.Create<AsteriskPjsipCredentialCleanupJob>("Reclaims expired browser SIP credentials from the Asterisk realtime store.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var credentialIssuer = serviceProvider.GetRequiredService<IAsteriskPjsipCredentialIssuer>();
        var logger = serviceProvider.GetRequiredService<ILogger<AsteriskPjsipCredentialCleanupJob>>();

        try
        {
            await credentialIssuer.CleanupExpiredAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while cleaning up expired Asterisk browser SIP credentials.");
        }
    }
}
