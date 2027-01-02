using System.Diagnostics;
using System.Diagnostics.Metrics;
using CrestApps.OrchardCore.Diagnostics;

namespace CrestApps.OrchardCore.SiteLimits.Core.Telemetry;

/// <summary>
/// The meter of Site Limits, <c>CrestApps.OrchardCore.SiteLimits</c>.
/// </summary>
public static class SiteLimitsTelemetry
{
    /// <summary>
    /// The name of the meter.
    /// </summary>
    public const string SourceName = CrestAppsOrchardCoreTelemetry.SourceNamePrefix + ".SiteLimits";

    /// <summary>
    /// The tag with the kind of limit.
    /// </summary>
    public const string KindTag = "kind";

    /// <summary>
    /// There was room.
    /// </summary>
    public const string OutcomeAllowed = "allowed";

    /// <summary>
    /// The limit was reached.
    /// </summary>
    public const string OutcomeRefused = "refused";

    /// <summary>
    /// Too many checks were being answered at once.
    /// </summary>
    public const string OutcomeBusy = "busy";

    /// <summary>
    /// The meter failed, so the limit was not applied.
    /// </summary>
    public const string OutcomeUnmeasured = "unmeasured";

    private static readonly Meter _meter = CrestAppsOrchardCoreTelemetry.CreateMeter("SiteLimits");

    private static readonly Counter<long> _checks = _meter.CreateCounter<long>(
        "crestapps.site_limits.checks",
        "{check}",
        "The number of times a limit of a site's plan was asked for, by kind and answer.");

    /// <summary>
    /// Records the answer to a check.
    /// </summary>
    /// <param name="kind">The kind of limit.</param>
    /// <param name="outcome">The answer.</param>
    public static void RecordCheck(string kind, string outcome)
    {
        var tags = new TagList
        {
            { KindTag, kind },
            { CrestAppsOrchardCoreTelemetry.OutcomeTag, outcome },
        };
        CrestAppsOrchardCoreTelemetry.AddTenantTag(ref tags);
        _checks.Add(1, tags);
    }
}
