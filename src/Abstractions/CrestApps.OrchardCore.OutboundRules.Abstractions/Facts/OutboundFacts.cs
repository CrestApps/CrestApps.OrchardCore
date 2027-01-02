namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Everything a decision is based on. It is collected once per decision and never changes after that.
/// </summary>
public sealed class OutboundFacts
{
    /// <summary>
    /// No facts.
    /// </summary>
    public static readonly OutboundFacts Empty = new([]);

    private readonly Dictionary<string, OutboundFact> _facts;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundFacts"/> class.
    /// </summary>
    /// <param name="facts">The facts. The last one with a key wins.</param>
    public OutboundFacts(IEnumerable<OutboundFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        _facts = new Dictionary<string, OutboundFact>(StringComparer.Ordinal);

        foreach (var fact in facts)
        {
            _facts[fact.Key] = fact;
        }
    }

    /// <summary>
    /// Gets every fact.
    /// </summary>
    public IReadOnlyCollection<OutboundFact> All => _facts.Values;

    /// <summary>
    /// Returns a fact. One nobody collected is <see cref="OutboundFactState.Unavailable"/>, so a rule whose source
    /// isn't registered refuses instead of passing.
    /// </summary>
    /// <param name="key">The key, one of <see cref="OutboundFactKeys"/>.</param>
    public OutboundFact Get(string key)
        => _facts.TryGetValue(key, out var fact)
            ? fact
            : OutboundFact.Unavailable(key, "No source gave this fact.");

    /// <summary>
    /// Returns whether a source gave the fact, whatever it could say.
    /// </summary>
    /// <param name="key">The key.</param>
    public bool Has(string key)
        => _facts.ContainsKey(key);
}
