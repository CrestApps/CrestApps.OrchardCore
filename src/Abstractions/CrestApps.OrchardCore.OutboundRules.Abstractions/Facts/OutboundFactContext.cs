using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// The contact the facts are collected for.
/// </summary>
public sealed class OutboundFactContext
{
    private readonly Func<string, CancellationToken, Task<OutboundFact>> _getFactAsync;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundFactContext"/> class.
    /// </summary>
    /// <param name="request">The contact.</param>
    /// <param name="ruleSet">The rules in force.</param>
    /// <param name="nowUtc">The time the contact is judged for.</param>
    /// <param name="isPreview">Whether nothing will be stored or sent.</param>
    /// <param name="getFactAsync">Reads a fact of another source.</param>
    public OutboundFactContext(
        OutboundContactRequest request,
        OutboundRuleSet ruleSet,
        DateTime nowUtc,
        bool isPreview = false,
        Func<string, CancellationToken, Task<OutboundFact>> getFactAsync = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(ruleSet);

        Request = request;
        RuleSet = ruleSet;
        NowUtc = nowUtc;
        IsPreview = isPreview;
        _getFactAsync = getFactAsync;
    }

    /// <summary>
    /// Gets the contact, with its channel, purpose and technology filled in.
    /// </summary>
    public OutboundContactRequest Request { get; }

    /// <summary>
    /// Gets the rules in force.
    /// </summary>
    public OutboundRuleSet RuleSet { get; }

    /// <summary>
    /// Gets the time the contact is judged for.
    /// </summary>
    public DateTime NowUtc { get; }

    /// <summary>
    /// Gets whether nothing will be stored or sent. A source that pays for an answer uses the one it has.
    /// </summary>
    public bool IsPreview { get; }

    /// <summary>
    /// Returns a fact of another source, which is read once for the decision.
    /// </summary>
    /// <param name="key">The fact's key.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public Task<OutboundFact> GetFactAsync(string key, CancellationToken cancellationToken = default)
        => _getFactAsync is null
            ? Task.FromResult(OutboundFact.Unavailable(key, "No source gave this fact."))
            : _getFactAsync(key, cancellationToken);
}
