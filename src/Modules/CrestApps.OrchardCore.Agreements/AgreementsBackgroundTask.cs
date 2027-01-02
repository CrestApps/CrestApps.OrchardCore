using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// Keeps agreements current: renews or expires the ones past their end, closes their periods that ended, and tells when
/// one is about to end or passes 80% and 100% of its hours.
/// </summary>
[BackgroundTask(
    Title = "Agreements",
    Schedule = "10 * * * *",
    Description = "Renews or expires agreements past their end, closes their periods that ended, and tells when one is about to end or passes 80% and 100% of its hours.",
    LockTimeout = 1_000,
    LockExpiration = 900_000)]
public sealed class AgreementsBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<CrestApps.OrchardCore.Agreements.Core.Services.AgreementLifecycle>().RunAsync(cancellationToken);
}
