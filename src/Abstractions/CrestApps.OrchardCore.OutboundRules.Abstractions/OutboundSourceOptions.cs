namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Every path that calls or texts people.
/// </summary>
public sealed class OutboundSourceOptions
{
    private readonly Dictionary<string, OutboundSource> _sources = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the paths by key.
    /// </summary>
    public IReadOnlyDictionary<string, OutboundSource> Sources => _sources;

    /// <summary>
    /// Adds a path, or changes one that was added.
    /// </summary>
    /// <param name="key">The path's key.</param>
    /// <param name="configure">Describes the path.</param>
    public void Add(string key, Action<OutboundSource> configure = null)
    {
        if (!_sources.TryGetValue(key, out var source))
        {
            source = new OutboundSource(key);
            _sources.Add(key, source);
        }

        configure?.Invoke(source);
    }
}
