namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// Every rule the platform knows, with the places they are about. It never changes: new data is a new set with another
/// version.
/// </summary>
public sealed class OutboundRuleSet
{
    /// <summary>
    /// A set without rules, which allows nothing.
    /// </summary>
    public static readonly OutboundRuleSet Empty = new("empty", [], []);

    private readonly Dictionary<string, OutboundRuleDefinition[]> _definitions;
    private readonly Dictionary<string, OutboundJurisdiction> _jurisdictions;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleSet"/> class.
    /// </summary>
    /// <param name="version">The version, made from the content.</param>
    /// <param name="definitions">The rules.</param>
    /// <param name="jurisdictions">The places.</param>
    public OutboundRuleSet(
        string version,
        IEnumerable<OutboundRuleDefinition> definitions,
        IEnumerable<OutboundJurisdiction> jurisdictions)
    {
        ArgumentException.ThrowIfNullOrEmpty(version);
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(jurisdictions);

        Version = version;
        Definitions = definitions.OrderBy(definition => definition.Id, StringComparer.Ordinal).ToArray();
        Jurisdictions = jurisdictions.OrderBy(jurisdiction => jurisdiction.Code, StringComparer.Ordinal).ToArray();

        _definitions = Definitions
            .GroupBy(definition => definition.Jurisdiction, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        _jurisdictions = Jurisdictions.ToDictionary(jurisdiction => jurisdiction.Code, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the version.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Gets the rules, by id.
    /// </summary>
    public IReadOnlyList<OutboundRuleDefinition> Definitions { get; }

    /// <summary>
    /// Gets the places, by code.
    /// </summary>
    public IReadOnlyList<OutboundJurisdiction> Jurisdictions { get; }

    /// <summary>
    /// Returns the country of a place: <c>US</c> for <c>US-FL</c>.
    /// </summary>
    /// <param name="jurisdiction">The place.</param>
    public static string GetCountry(string jurisdiction)
    {
        if (string.IsNullOrEmpty(jurisdiction))
        {
            return null;
        }

        var separator = jurisdiction.IndexOf('-', StringComparison.Ordinal);

        return separator < 0 ? jurisdiction : jurisdiction[..separator];
    }

    /// <summary>
    /// Returns a place, or <see langword="null"/> when the data doesn't name it.
    /// </summary>
    /// <param name="code">The place's code.</param>
    public OutboundJurisdiction GetJurisdiction(string code)
        => string.IsNullOrEmpty(code) ? null : _jurisdictions.GetValueOrDefault(code);

    /// <summary>
    /// Returns the rules of one place, without those of its country.
    /// </summary>
    /// <param name="jurisdiction">The place.</param>
    public IReadOnlyList<OutboundRuleDefinition> GetDefinitions(string jurisdiction)
        => string.IsNullOrEmpty(jurisdiction) ? [] : _definitions.GetValueOrDefault(jurisdiction) ?? [];
}
