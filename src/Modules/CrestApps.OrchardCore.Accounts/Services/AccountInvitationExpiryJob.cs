using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Every hour: expires the account invitations whose time ran out, so what they held, such as a course seat, is
/// released.
/// </summary>
internal sealed class AccountInvitationExpiryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AccountInvitationExpiry";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AccountInvitationExpiryJob>("Account invitation expiry");
        job.Description = LocalizationSource.Create<AccountInvitationExpiryJob>("Expires the account invitations nobody accepted in time.");
        job.Schedule = "25 * * * *";
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<IAccountInvitationService>().ExpireDueAsync(cancellationToken);
}
