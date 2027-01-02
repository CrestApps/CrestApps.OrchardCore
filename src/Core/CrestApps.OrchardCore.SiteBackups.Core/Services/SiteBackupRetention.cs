using System.Globalization;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// How long the backups of a site are kept: all of them at first, then one of each day, one of each week and one of each
/// month.
/// </summary>
/// <param name="AllDays">The days every backup is kept.</param>
/// <param name="Days">The days one backup of each day is kept.</param>
/// <param name="Weeks">The weeks one backup of each week is kept.</param>
/// <param name="Months">The months one backup of each month is kept.</param>
public sealed record SiteBackupRetention(int AllDays, int Days, int Weeks, int Months)
{
    private const int DaysOfWeek = 7;
    private const int DaysOfMonth = 31;

    /// <summary>
    /// Chooses the backups that are no longer kept.
    /// </summary>
    /// <param name="backups">The backups of a site.</param>
    /// <param name="nowUtc">The current UTC time.</param>
    /// <param name="keepNewest">Whether the newest one is kept however old it is. It is, as long as the site is there.</param>
    /// <returns>The backups to remove.</returns>
    public IReadOnlyList<SiteBackupLocation> ChooseExpired(IEnumerable<SiteBackupLocation> backups, DateTime nowUtc, bool keepNewest)
    {
        ArgumentNullException.ThrowIfNull(backups);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var expired = new List<SiteBackupLocation>();
        var isNewest = true;

        // The newest of a day, a week and a month comes first, so it is the one that is kept.
        foreach (var backup in backups.OrderByDescending(backup => backup.TakenUtc).ThenByDescending(backup => backup.BackupId, StringComparer.Ordinal))
        {
            var age = nowUtc - backup.TakenUtc;
            var day = backup.TakenUtc.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var week = string.Create(CultureInfo.InvariantCulture, $"{ISOWeek.GetYear(backup.TakenUtc)}W{ISOWeek.GetWeekOfYear(backup.TakenUtc)}");
            var month = backup.TakenUtc.ToString("yyyy-MM", CultureInfo.InvariantCulture);

            // Each has to be looked at, as a backup that is the newest of its week is also the one of its month.
            var isKept = (isNewest && keepNewest) | age < TimeSpan.FromDays(AllDays);
            isKept |= seen.Add(day) & age < TimeSpan.FromDays(Days);
            isKept |= seen.Add(week) & age < TimeSpan.FromDays(Weeks * DaysOfWeek);
            isKept |= seen.Add(month) & age < TimeSpan.FromDays(Months * DaysOfMonth);
            isNewest = false;

            if (!isKept)
            {
                expired.Add(backup);
            }
        }

        return expired;
    }
}
