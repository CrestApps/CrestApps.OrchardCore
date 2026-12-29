using CrestApps.OrchardCore.AccountingSync.Models;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Remembers, while the site runs, when every issued document in range was last checked for an entry in the sync log and
/// with which settings, so the task that runs every few minutes looks at the recent ones only. Other settings, such as an
/// earlier day to send documents from, a restart or a day gone by check all of them again.
/// </summary>
public sealed class AccountingBackfillState
{
    private static readonly TimeSpan _fullCheckInterval = TimeSpan.FromDays(1);

    private readonly Lock _lock = new();
    private string _settings;
    private DateTime _checkedUtc;

    /// <summary>
    /// Returns whether every document in range is to be checked.
    /// </summary>
    /// <param name="settings">The settings of the sync.</param>
    /// <param name="utcNow">The current time.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool NeedsFullCheck(AccountingSyncSettings settings, DateTime utcNow)
    {
        lock (_lock)
        {
            return !string.Equals(_settings, SettingsOf(settings), StringComparison.Ordinal) || utcNow - _checkedUtc >= _fullCheckInterval;
        }
    }

    /// <summary>
    /// Records that every document in range was checked, and the missing ones queued.
    /// </summary>
    /// <param name="settings">The settings they were checked with.</param>
    /// <param name="utcNow">When the check began.</param>
    public void Checked(AccountingSyncSettings settings, DateTime utcNow)
    {
        lock (_lock)
        {
            _settings = SettingsOf(settings);
            _checkedUtc = utcNow;
        }
    }

    private static string SettingsOf(AccountingSyncSettings settings)
        => $"{settings.ProviderName}|{settings.ExportFrom:O}|{settings.ExportInvoices}|{settings.ExportCreditNotes}";
}
