using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// An <see cref="InMemoryNamedCatalog{T}"/> for records found by their name and source, ignoring case.
/// </summary>
/// <typeparam name="T">The record type.</typeparam>
public class InMemoryNamedSourceCatalog<T> : InMemoryNamedCatalog<T>, INamedSourceCatalog<T>
    where T : CatalogItem, INameAwareModel, ISourceAwareModel
{
    public ValueTask<T> GetAsync(string name, string source, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(Entries.FirstOrDefault(entry =>
            string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(entry.Source, source, StringComparison.OrdinalIgnoreCase)));

    public ValueTask<IReadOnlyCollection<T>> GetAsync(string source, CancellationToken cancellationToken = default)
        => ValueTask.FromResult<IReadOnlyCollection<T>>(Entries.Where(entry => string.Equals(entry.Source, source, StringComparison.OrdinalIgnoreCase)).ToList());
}
