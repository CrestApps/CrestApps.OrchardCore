using System.Diagnostics;
using System.Diagnostics.Metrics;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Core.Telemetry;

/// <summary>
/// Telemetry of the backups of sites.
/// </summary>
public static class SiteBackupsTelemetry
{
    /// <summary>
    /// The name of the meter and the activity source.
    /// </summary>
    public const string SourceName = CrestAppsOrchardCoreTelemetry.SourceNamePrefix + ".SiteBackups";

    /// <summary>
    /// The tag that says why a backup failed, as one of <see cref="SiteBackupErrors"/>.
    /// </summary>
    public const string ReasonTag = "reason";

    /// <summary>
    /// The tag that says what a site is restored to.
    /// </summary>
    public const string KindTag = "kind";

    private static readonly Meter _meter = CrestAppsOrchardCoreTelemetry.CreateMeter("SiteBackups");
    private static readonly ActivitySource _source = CrestAppsOrchardCoreTelemetry.CreateActivitySource("SiteBackups");

    private static readonly Histogram<double> _duration = CrestAppsOrchardCoreTelemetry.CreateDurationHistogram(
        _meter,
        "crestapps.site_backups.backup.duration",
        "The duration of taking a backup of a site.",
        CrestAppsOrchardCoreTelemetry.LongDurationBucketBoundaries);

    private static readonly Histogram<double> _restoreDuration = CrestAppsOrchardCoreTelemetry.CreateDurationHistogram(
        _meter,
        "crestapps.site_backups.restore.duration",
        "The duration of restoring a site or trying a backup.",
        CrestAppsOrchardCoreTelemetry.LongDurationBucketBoundaries);

    private static readonly Counter<long> _stored = _meter.CreateCounter<long>(
        "crestapps.site_backups.stored",
        "By",
        "The bytes the store took for new backups of sites.");

    /// <summary>
    /// Measures a backup that is being taken.
    /// </summary>
    /// <returns>The scope of the measurement.</returns>
    public static TelemetryScope StartBackup()
        => TelemetryScope.Start(_source, "crestapps.site_backups.backup", _duration, []);

    /// <summary>
    /// Starts measuring a restore.
    /// </summary>
    /// <param name="kind">What the site is restored to.</param>
    /// <returns>The measurement, to be disposed when the restore ends.</returns>
    public static TelemetryScope StartRestore(SiteRestoreKind kind)
        => TelemetryScope.Start(_source, "crestapps.site_backups.restore", _restoreDuration, [new(KindTag, kind.ToString())]);

    /// <summary>
    /// Records what the store took.
    /// </summary>
    /// <param name="size">The bytes.</param>
    public static void RecordStored(long size)
    {
        var tags = new TagList();
        CrestAppsOrchardCoreTelemetry.AddTenantTag(ref tags);
        _stored.Add(size, tags);
    }
}
