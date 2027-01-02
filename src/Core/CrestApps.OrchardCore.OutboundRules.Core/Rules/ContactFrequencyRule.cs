using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Keeps how often a person may be contacted: the caps of the person's place, and the site's own cap on top.
/// </summary>
public sealed class ContactFrequencyRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "own-frequency";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Frequency;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.Attempts,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var rules = context.GetRules(OutboundRuleFamilies.Frequency);
        var hasOwnCap = context.Site.MaximumAttempts is > 0 && (context.IsMarketing || context.IsAutomated) && !IsAnswer(context.Request);

        if (rules.Count == 0 && !hasOwnCap)
        {
            yield break;
        }

        var fact = context.Facts.Get(OutboundFactKeys.Attempts);

        if (fact.State != OutboundFactState.Known)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.Attempts);

            yield break;
        }

        var attempts = fact.As<AttemptsFact>().Attempts;

        foreach (var applicable in rules)
        {
            var parameters = applicable.Version.GetParameters<FrequencyParameters>();
            var scope = applicable.Definition.AppliesTo;

            var counted = attempts.Where(attempt =>
                IsCountedChannel(parameters, attempt, context.Request.Channel) &&
                (scope.Purposes.Length == 0 || scope.Purposes.Contains(attempt.Purpose, StringComparer.OrdinalIgnoreCase)) &&
                !scope.ExceptPurposes.Contains(attempt.Purpose, StringComparer.OrdinalIgnoreCase) &&
                (!parameters.SameTopicOnly || IsSameTopic(attempt.Topic, context.Request.Topic)));

            yield return Judge(context, counted, parameters.MaximumAttempts, parameters.WindowHours).For(applicable);
        }

        if (hasOwnCap)
        {
            yield return Judge(context, attempts, context.Site.MaximumAttempts.Value, Math.Max(1, context.Site.AttemptWindowHours));
        }
    }

    private OutboundRuleResult Judge(OutboundRuleContext context, IEnumerable<AttemptFact> attempts, int maximum, int windowHours)
    {
        var since = context.NowUtc.AddHours(-windowHours);
        var inWindow = attempts.Where(attempt => attempt.AtUtc > since).Select(attempt => attempt.AtUtc).Order().ToArray();
        var detail = string.Create(CultureInfo.InvariantCulture, $"{inWindow.Length}/{maximum}");

        // One more is allowed as soon as the oldest that fills the cap has left the window.
        return inWindow.Length < maximum
            ? this.Pass(detail)
            : this.Wait(inWindow[^maximum].AddHours(windowHours), OutboundReasonCodes.TooManyAttempts, detail);
    }

    private static bool IsAnswer(OutboundContactRequest request)
        => request.Purpose is ConsentPurposes.ConversationReply
            or ConsentPurposes.SecurityCode
            or ConsentPurposes.ComplianceReply
            or ConsentPurposes.ServiceTransfer
            or ConsentPurposes.RequestedCallback;

    private static bool IsCountedChannel(FrequencyParameters parameters, AttemptFact attempt, string channel)
        => parameters.CountedChannels.Length == 0
            ? string.Equals(attempt.Channel, channel, StringComparison.OrdinalIgnoreCase)
            : parameters.CountedChannels.Contains(attempt.Channel, StringComparer.OrdinalIgnoreCase);

    // An attempt that doesn't say what it was about may have been about this.
    private static bool IsSameTopic(string attemptTopic, string topic)
        => string.IsNullOrEmpty(attemptTopic) ||
            string.IsNullOrEmpty(topic) ||
            string.Equals(attemptTopic, topic, StringComparison.OrdinalIgnoreCase);
}
