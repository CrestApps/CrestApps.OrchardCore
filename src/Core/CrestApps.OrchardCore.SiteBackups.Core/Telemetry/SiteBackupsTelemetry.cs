using System.Diagnostics;
using System.Diagnostics.Metrics;
using CrestApps.OrchardCore.Diagnostics;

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

    private static readonly Meter _meter = CrestAppsOrchardCoreTelemetry.CreateMeter("SiteBackups");
    private static readonly ActivitySource _source = CrestAppsOrchardCoreTelemetry.CreateActivitySource("SiteBackups");

    private static readonly Histogram<double> _duration = CrestAppsOrchardCoreTelemetry.CreateDurationHistogram(
        _meter,
        "crestapps.site_backups.backup.duration",
        "The duration of taking a backup of a site.",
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
