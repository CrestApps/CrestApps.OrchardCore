using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Tells the people who look after the sites that a backup failed.
/// </summary>
public interface ISiteBackupAlertSender
{
    /// <summary>
    /// Sends the alert.
    /// </summary>
    /// <param name="backup">The backup that failed.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it was sent.</returns>
    Task SendFailedAsync(SiteBackup backup, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends the alert that a backup couldn't be brought back in a trial.
    /// </summary>
    /// <param name="drill">The trial.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it was sent.</returns>
    Task SendDrillFailedAsync(SiteRestore drill, CancellationToken cancellationToken = default);
}
