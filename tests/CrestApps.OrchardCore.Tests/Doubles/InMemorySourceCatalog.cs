using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// An <see cref="InMemoryCatalog{T}"/> for records kept by source.
/// </summary>
/// <typeparam name="T">The record type.</typeparam>
public sealed class InMemorySourceCatalog<T> : InMemoryCatalog<T>, ISourceCatalog<T>
    where T : CatalogItem, ISourceAwareModel
{
    public ValueTask<IReadOnlyCollection<T>> GetAsync(string source, CancellationToken cancellationToken = default)
        => ValueTask.FromResult<IReadOnlyCollection<T>>(Entries.Where(entry => entry.Source == source).ToList());
}
