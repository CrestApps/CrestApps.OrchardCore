using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.BackgroundTasks;

/// <summary>
/// Deletes quarantined emails older than 30 days, released, dismissed or still held, and the sender throttle's windows
/// of senders who sent nothing for a day, so neither keeps a person's mail longer than it is useful.
/// </summary>
[BackgroundTask(
    Title = "Email Quarantine Pruning",
    Schedule = "17 * * * *",
    Description = "Deletes quarantined emails older than 30 days and idle sender throttle windows.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
public sealed class EmailQuarantinePruningBackgroundTask : IBackgroundTask
{
    /// <summary>
    /// How long a quarantined email is kept.
    /// </summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private const int BatchSize = 200;
    private const int MaxBatches = 20;

    /// <inheritdoc/>
    public async Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var quarantine = serviceProvider.GetRequiredService<IEmailQuarantine>();
        var windows = serviceProvider.GetRequiredService<IEmailInboundSenderWindowStore>();
        var session = serviceProvider.GetRequiredService<ISession>();
        var now = serviceProvider.GetRequiredService<IClock>().UtcNow;
        var deleted = 0;

        for (var batch = 0; batch < MaxBatches && !cancellationToken.IsCancellationRequested; batch++)
        {
            var count = await quarantine.PruneAsync(now.Subtract(Retention), BatchSize, cancellationToken);

            // The longest window is a day, so a window idle for longer counts nothing.
            count += await windows.DeleteOlderThanAsync(now.AddMinutes(-EmailInboundThrottleSettings.MaxWindowMinutes), BatchSize, cancellationToken);

            if (count == 0)
            {
                break;
            }

            // Each batch is committed on its own.
            await session.SaveChangesAsync(cancellationToken);
            deleted += count;
        }

        if (deleted > 0)
        {
            var logger = serviceProvider.GetRequiredService<ILogger<EmailQuarantinePruningBackgroundTask>>();

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Deleted {Count} old quarantined emails and idle sender windows.", deleted);
            }
        }
    }
}
