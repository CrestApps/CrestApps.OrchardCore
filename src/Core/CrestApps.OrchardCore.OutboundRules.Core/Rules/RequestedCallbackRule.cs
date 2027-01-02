using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Asks for the evidence of a callback: a request from this number that isn't too old. Without it the contact isn't a
/// requested callback, and calling it one would avoid the rules of the others.
/// </summary>
public sealed class RequestedCallbackRule : IOutboundRule
{
    /// <summary>
    /// How many days a request counts where no rule data says so.
    /// </summary>
    public const int DefaultMaximumDays = 30;

    private static readonly TimeSpan _clockTolerance = TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    public string Name => "requested-callback";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.RequestedCallback;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } = [];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!string.Equals(context.Request.Purpose, ConsentPurposes.RequestedCallback, StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        var callback = context.Request.CallbackRequest;

        if (callback is null || callback.Number != context.Request.Destination || callback.RequestedUtc > context.NowUtc + _clockTolerance)
        {
            yield return this.Refuse(OutboundReasonCodes.CallbackNotRequested);

            yield break;
        }

        var days = DefaultMaximumDays;
        ApplicableRule strictest = null;

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.RequestedCallback))
        {
            var parameters = applicable.Version.GetParameters<RequestedCallbackParameters>();

            if (strictest is null || parameters.MaximumDays < days)
            {
                days = parameters.MaximumDays;
                strictest = applicable;
            }
        }

        if (context.Site.CallbackRequestDays is int ownDays && ownDays > 0 && ownDays < days)
        {
            days = ownDays;
            strictest = null;
        }

        var result = context.NowUtc - callback.RequestedUtc > TimeSpan.FromDays(days)
            ? this.Refuse(OutboundReasonCodes.CallbackTooOld)
            : this.Pass(callback.RecordId);

        yield return strictest is null ? result : result.For(strictest);
    }
}
