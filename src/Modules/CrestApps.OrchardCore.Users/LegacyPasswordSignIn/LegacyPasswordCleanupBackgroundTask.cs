using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Users.Core.LegacyPasswords;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Users.LegacyPasswordSignIn;

/// <summary>
/// Deletes the passwords of another system that nobody used in time.
/// </summary>
[BackgroundTask(
    Title = "Delete unused passwords of another system",
    Schedule = "20 3 * * *",
    Description = "Deletes the password hashes that came from another system when their owner has not signed in for 90 days.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
internal sealed class LegacyPasswordCleanupBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
            run.AddItems(await serviceProvider.GetRequiredService<LegacyPasswordService>().ClearExpiredAsync(cancellationToken), "done"));
}
