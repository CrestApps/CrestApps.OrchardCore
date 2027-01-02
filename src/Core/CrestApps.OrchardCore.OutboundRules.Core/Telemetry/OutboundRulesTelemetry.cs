using System.Diagnostics;
using System.Diagnostics.Metrics;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Telemetry;

/// <summary>
/// The meter of the outbound rules, <c>CrestApps.OrchardCore.OutboundRules</c>. It counts decisions by path, outcome
/// and reason; no number, person or attempt is on it.
/// </summary>
public static class OutboundRulesTelemetry
{
    /// <summary>
    /// The name of the meter.
    /// </summary>
    public const string SourceName = CrestAppsOrchardCoreTelemetry.SourceNamePrefix + ".OutboundRules";

    /// <summary>
    /// The tag that carries the path's key.
    /// </summary>
    public const string SourceTag = "source";

    /// <summary>
    /// The tag that says which question was asked: <c>decide</c>, <c>confirm</c> or <c>preview</c>.
    /// </summary>
    public const string StepTag = "step";

    /// <summary>
    /// The tag that carries the reason, one of <see cref="OutboundReasonCodes"/>.
    /// </summary>
    public const string ReasonTag = "reason";

    /// <summary>
    /// The tag that carries the family of the rule that decided.
    /// </summary>
    public const string FamilyTag = "family";

    /// <summary>
    /// The path of a decision whose key isn't registered, so a made-up key can't become a tag of its own.
    /// </summary>
    public const string UnknownSource = "unknown";

    /// <summary>
    /// The meter.
    /// </summary>
    public static Meter Meter { get; } = CrestAppsOrchardCoreTelemetry.CreateMeter("OutboundRules");

    /// <summary>
    /// The duration of a decision, tagged with the path, the step, the outcome, the reason and the family.
    /// </summary>
    public static Histogram<double> DecisionDuration { get; } = CrestAppsOrchardCoreTelemetry.CreateDurationHistogram(
        Meter,
        "crestapps.outbound_rules.decision.duration",
        "The duration of a decision about an outbound call or text.");

    /// <summary>
    /// The refusals of a permit at the carrier adapter, tagged with the reason.
    /// </summary>
    public static Counter<long> PermitRefusals { get; } = Meter.CreateCounter<long>(
        "crestapps.outbound_rules.permit.refusals",
        "{refusal}",
        "The legs a carrier adapter didn't make because their permit couldn't be used.");

    /// <summary>
    /// Records a decision.
    /// </summary>
    /// <param name="sourceKey">The registered path, or <see cref="UnknownSource"/>.</param>
    /// <param name="step">The question.</param>
    /// <param name="decision">The decision.</param>
    /// <param name="elapsed">How long it took.</param>
    public static void RecordDecision(string sourceKey, string step, OutboundDecision decision, TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(decision);

        var tags = new TagList
        {
            { SourceTag, sourceKey },
            { StepTag, step },
            { CrestAppsOrchardCoreTelemetry.OutcomeTag, decision.Outcome switch
                {
                    OutboundOutcome.Allowed => "allowed",
                    OutboundOutcome.NotBefore => "not_before",
                    _ => "refused",
                }
            },
            { ReasonTag, decision.ReasonCode },
            { FamilyTag, decision.DecidingResult?.Family ?? "none" },
        };

        CrestAppsOrchardCoreTelemetry.AddTenantTag(ref tags);
        DecisionDuration.Record(elapsed.TotalSeconds, tags);
    }

    /// <summary>
    /// Records a leg that wasn't made because its permit couldn't be used.
    /// </summary>
    /// <param name="problem">What was wrong with the permit.</param>
    public static void RecordPermitRefusal(OutboundPermitProblem problem)
    {
        var tags = new TagList
        {
            { ReasonTag, problem.ToString() },
        };

        CrestAppsOrchardCoreTelemetry.AddTenantTag(ref tags);
        PermitRefusals.Add(1, tags);
    }
}
