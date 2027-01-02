using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Refuses application texts from a number that isn't registered where carriers ask for it.
/// </summary>
public sealed class MessagingRegistrationRule : IOutboundRule
{
    /// <summary>
    /// The detail of a text whose carrier can't say how the number is registered.
    /// </summary>
    public const string NotCheckedDetail = "not-checked";

    /// <inheritdoc/>
    public string Name => "sender-registration";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Registration;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.SenderRegistration,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var fact = context.Facts.Get(OutboundFactKeys.SenderRegistration);

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.Registration))
        {
            yield return Judge(context, fact, applicable.Version.GetParameters<RegistrationParameters>()).For(applicable);
        }
    }

    private OutboundRuleResult Judge(OutboundRuleContext context, OutboundFact fact, RegistrationParameters parameters)
    {
        if (fact.State == OutboundFactState.Unavailable)
        {
            return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.SenderRegistration);
        }

        if (fact.State == OutboundFactState.Unknown)
        {
            return this.Pass(NotCheckedDetail);
        }

        var registration = fact.As<SenderRegistrationFact>();

        if (registration.IsLastKnown && context.NowUtc - registration.AsOfUtc > TimeSpan.FromHours(parameters.LastKnownHours))
        {
            return this.Refuse(OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.SenderRegistration);
        }

        return registration.State is SenderRegistrationState.Registered or SenderRegistrationState.NotNeeded
            ? this.Pass(registration.State.ToString())
            : this.Refuse(OutboundReasonCodes.SenderNotRegistered, registration.State.ToString());
    }
}
