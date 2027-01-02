using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Says what a recorded call owes the person. Every place they can be in counts, so the strictest one decides.
/// </summary>
public sealed class RecordingRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "recording";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Recording;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } = [];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!context.Request.IsRecorded)
        {
            yield break;
        }

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.Recording))
        {
            var parameters = applicable.Version.GetParameters<RecordingParameters>();
            var obligations = new List<OutboundObligation>();

            if (parameters.Disclose || parameters.ConsentOfAll)
            {
                obligations.Add(new OutboundObligation(OutboundObligationKinds.DiscloseRecording, null, applicable.Definition.Id));
            }

            if (parameters.ConsentOfAll)
            {
                obligations.Add(new OutboundObligation(OutboundObligationKinds.RecordingConsentOfAll, null, applicable.Definition.Id));
            }

            yield return this.Pass().For(applicable) with
            {
                Obligations = obligations,
            };
        }
    }
}
