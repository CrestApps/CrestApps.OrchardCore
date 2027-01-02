using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Says what an artificial voice owes the person: that it is one, who calls, and how to stop it. An AI that holds a
/// conversation always says that it is an AI, whatever the law of the place asks.
/// </summary>
public sealed class VoiceDisclosureRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "voice-disclosure";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Voice;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } = [];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!string.Equals(context.Request.Channel, ConsentChannels.Phone, StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        if ((context.Request.Technology & (OutboundTechnology.AIConversation | OutboundTechnology.ArtificialVoice)) != 0)
        {
            yield return this.Pass() with
            {
                Obligations = [new OutboundObligation(OutboundObligationKinds.DiscloseArtificialVoice, null, Name)],
            };
        }

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.Voice))
        {
            var parameters = applicable.Version.GetParameters<VoiceParameters>();
            var obligations = new List<OutboundObligation>();

            Add(parameters.DiscloseArtificialVoice, OutboundObligationKinds.DiscloseArtificialVoice);
            Add(parameters.IdentifyCaller, OutboundObligationKinds.IdentifyCaller);
            Add(parameters.OfferOptOut, OutboundObligationKinds.OptOutMechanism);

            yield return this.Pass().For(applicable) with
            {
                Obligations = obligations,
            };

            void Add(bool isNeeded, string kind)
            {
                if (isNeeded)
                {
                    obligations.Add(new OutboundObligation(kind, null, applicable.Definition.Id));
                }
            }
        }
    }
}
