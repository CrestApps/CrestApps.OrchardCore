using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Handlers;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// A source catalog manager kept in memory that applies JSON the way the catalog handlers do.
/// </summary>
internal sealed class InMemorySourceManager<T> : ISourceCatalogManager<T>
    where T : IngestionSource, new()
{
    public List<T> Entries { get; } = [];

    public ValueTask<T> FindByIdAsync(string id, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(Entries.FirstOrDefault(entry => entry.ItemId == id));

    public ValueTask<IEnumerable<T>> GetAllAsync(CancellationToken cancellationToken = default)
        => ValueTask.FromResult<IEnumerable<T>>(Entries.ToList());

    public ValueTask<PageResult<T>> PageAsync<TQuery>(int page, int pageSize, TQuery context, CancellationToken cancellationToken = default)
        where TQuery : QueryContext
        => throw new NotSupportedException();

    public ValueTask<bool> DeleteAsync(T model, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(Entries.Remove(model));

    public ValueTask CreateAsync(T model, CancellationToken cancellationToken = default)
    {
        Entries.Add(model);

        return ValueTask.CompletedTask;
    }

    // As CrestApps.Core does, what the data leaves out of the properties keeps its stored value, at every level, and the
    // credentials are settled after that.
    public async ValueTask UpdateAsync(T model, JsonNode data, CancellationToken cancellationToken = default)
    {
        var properties = JsonSerializer.SerializeToNode(model.Properties, CatalogDeploymentSerializer.Options).AsObject();

        CatalogDeploymentSerializer.Populate(model, data);

        if (data?[nameof(IngestionSource.Properties)] is JsonObject incoming)
        {
            model.Properties = JsonSerializer.Deserialize<Dictionary<string, object>>(AISourceCatalogApi.Merge(properties, incoming), CatalogDeploymentSerializer.Options);
        }

        await new ImportedCredentialHandler<T>().UpdatingAsync(new UpdatingContext<T>(model, data), cancellationToken);
    }

    public ValueTask<ValidationResultDetails> ValidateAsync(T model, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(new ValidationResultDetails());

    public ValueTask<T> NewAsync(string source, JsonNode data, CancellationToken cancellationToken = default)
    {
        var entry = new T { Source = source };

        CatalogDeploymentSerializer.Populate(entry, data);
        entry.Source = source;

        return ValueTask.FromResult(entry);
    }

    public ValueTask<IEnumerable<T>> GetAsync(string source, CancellationToken cancellationToken = default)
        => ValueTask.FromResult<IEnumerable<T>>(Entries.Where(entry => entry.Source == source).ToList());

    public ValueTask<IEnumerable<T>> FindBySourceAsync(string source, CancellationToken cancellationToken = default)
        => GetAsync(source, cancellationToken);
}
