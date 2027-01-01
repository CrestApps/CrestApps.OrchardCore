namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Asks the sources in their order, each only for the outside records none before it knew.
/// </summary>
public sealed class ExternalRecordLookup : IExternalRecordLookup
{
    private readonly IExternalRecordSource[] _sources;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalRecordLookup"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    public ExternalRecordLookup(IEnumerable<IExternalRecordSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        _sources = [.. sources.OrderBy(source => source.Order)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<ExternalRecordKey, RecordRef>> FindAsync(IReadOnlyCollection<ExternalRecordKey> keys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var found = new Dictionary<ExternalRecordKey, RecordRef>();
        var open = keys.Where(key => !key.IsEmpty).ToHashSet();

        foreach (var source in _sources)
        {
            if (open.Count == 0)
            {
                break;
            }

            foreach (var (key, record) in await source.FindAsync(open.ToArray(), cancellationToken))
            {
                if (!record.IsEmpty && open.Remove(key))
                {
                    found[key] = record;
                }
            }
        }

        return found;
    }
}
