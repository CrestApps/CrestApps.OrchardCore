using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Says what a text has to contain: who sends it, and how to stop it.
/// </summary>
public sealed class MessageContentRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "message-content";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.MessageContent;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } = [];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.MessageContent))
        {
            var parameters = applicable.Version.GetParameters<MessageContentParameters>();
            var obligations = new List<OutboundObligation>();

            if (parameters.NameSender)
            {
                obligations.Add(new OutboundObligation(OutboundObligationKinds.NameSender, null, applicable.Definition.Id));
            }

            if (parameters.OptOutLine)
            {
                obligations.Add(new OutboundObligation(OutboundObligationKinds.OptOutLine, null, applicable.Definition.Id));
            }

            yield return this.Pass().For(applicable) with
            {
                Obligations = obligations,
            };
        }
    }
}
