using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Finishes the conversions of signed proposals that were interrupted, failed, or waited for the master agreement.
/// </summary>
[BackgroundTask(
    Title = "Signed proposals",
    Schedule = "*/2 * * * *",
    Description = "Turns signed proposals into agreements and invoices when that was interrupted, failed, or waited for another signature.",
    LockTimeout = 3_000,
    LockExpiration = 1_800_000)]
public sealed class ProposalBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<IProposalConversionService>().ConvertDueAsync(cancellationToken);
}
