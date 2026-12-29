namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The kinds of items a profile can hold.
/// </summary>
public sealed class ThemeProfileItemOptions
{
    private readonly Dictionary<string, ThemeProfileItemSource> _sources = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the kinds by name.
    /// </summary>
    public IReadOnlyDictionary<string, ThemeProfileItemSource> Sources => _sources;

    /// <summary>
    /// Adds a kind, or changes the one by that name.
    /// </summary>
    /// <param name="name">The name of the kind, kept in every item.</param>
    /// <param name="configure">Sets what the kind is called, what it needs and how it is shown.</param>
    public void AddSource(string name, Action<ThemeProfileItemSource> configure)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(configure);

        if (!_sources.TryGetValue(name, out var source))
        {
            _sources[name] = source = new ThemeProfileItemSource(name);
        }

        configure(source);
    }
}
