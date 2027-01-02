using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// How often one site is backed up and how long its backups are kept.
/// </summary>
/// <param name="Every">The time between two backups, or <see langword="null"/> for none that is taken on its own.</param>
/// <param name="Retention">How long they are kept.</param>
public sealed record SiteBackupPlan(TimeSpan? Every, SiteBackupRetention Retention)
{
    /// <summary>
    /// Puts together what the plan of a site and the settings say.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="subject">The site, or <see langword="null"/> when it is gone.</param>
    /// <returns>What applies. When the plan says how many days backups are kept, none is kept longer.</returns>
    public static SiteBackupPlan For(SiteBackupSettings settings, SiteBackupSubject subject)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var hours = Limit(subject?.EveryHours) ?? settings.EveryHours;
        var retention = Limit(subject?.KeepDays) is { } days
            ? new SiteBackupRetention(Math.Min(settings.KeepAllDays, Math.Max(1, days)), Math.Max(1, days), 0, 0)
            : new SiteBackupRetention(settings.KeepAllDays, settings.KeepDays, settings.KeepWeeks, settings.KeepMonths);

        return new SiteBackupPlan(hours > 0 ? TimeSpan.FromHours(hours) : null, retention);

        // A plan can hold any number.
        static int? Limit(long? value)
            => value is null ? null : (int)Math.Clamp(value.Value, 0, 36_500);
    }
}
