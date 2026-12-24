using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Every minute: does what is left to do after signature requests were answered, such as a certificate that could not be
/// made or an observer that failed.
/// </summary>
[BackgroundTask(
    Title = "Signature follow-ups",
    Schedule = "* * * * *",
    Description = "Makes the certificates of signed documents, and tells the modules concerned about an answer, when that failed at the time.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
internal sealed class SignatureFollowUpBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var (done, failed) = await serviceProvider.GetRequiredService<SignatureFollowUps>().RunDueAsync(cancellationToken);

            run.AddItems(done, "done");
            run.AddItems(failed, "failed");

            if (done + failed == 0)
            {
                run.Skip();
            }
        });
}
