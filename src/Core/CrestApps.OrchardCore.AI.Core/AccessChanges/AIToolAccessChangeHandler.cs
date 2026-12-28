using CrestApps.Core.Handlers;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Records the changes a save makes to the access settings of a catalog record, whichever path saves it: the record's
/// settings are kept as read in the scope and compared when it is created, updated or deleted.
/// </summary>
/// <typeparam name="T">The type of record.</typeparam>
public abstract class AIToolAccessChangeHandler<T> : CatalogEntryHandlerBase<T>
    where T : CatalogItem
{
    private readonly AIToolAccessChangeRecorder _recorder;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolAccessChangeHandler{T}"/> class.
    /// </summary>
    /// <param name="recorder">The recorder.</param>
    protected AIToolAccessChangeHandler(AIToolAccessChangeRecorder recorder)
    {
        _recorder = recorder;
    }

    /// <summary>
    /// Gets the type of record, as recorded.
    /// </summary>
    protected abstract string ResourceType { get; }

    /// <summary>
    /// Gets a record's name, as recorded.
    /// </summary>
    /// <param name="entry">The record.</param>
    /// <returns>The name.</returns>
    protected abstract string GetName(T entry);

    /// <summary>
    /// Gets a record's access settings by name; a setting that is not set is left out.
    /// </summary>
    /// <param name="entry">The record.</param>
    /// <returns>The settings.</returns>
    protected abstract IReadOnlyDictionary<string, AIToolAccessSnapshot> GetSettings(T entry);

    /// <inheritdoc/>
    public override Task LoadedAsync(LoadedContext<T> context, CancellationToken cancellationToken = default)
    {
        if (context?.Model is { } entry && Applies(entry))
        {
            _recorder.Read(ResourceType, entry.ItemId, GetSettings(entry));
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task CreatedAsync(CreatedContext<T> context, CancellationToken cancellationToken = default)
        => context?.Model is { } entry && Applies(entry)
            ? _recorder.SavedAsync(ResourceType, entry.ItemId, GetName(entry), GetSettings(entry), created: true, cancellationToken)
            : Task.CompletedTask;

    /// <inheritdoc/>
    public override Task UpdatedAsync(UpdatedContext<T> context, CancellationToken cancellationToken = default)
        => context?.Model is { } entry && Applies(entry)
            ? _recorder.SavedAsync(ResourceType, entry.ItemId, GetName(entry), GetSettings(entry), created: false, cancellationToken)
            : Task.CompletedTask;

    /// <inheritdoc/>
    public override Task DeletedAsync(DeletedContext<T> context, CancellationToken cancellationToken = default)
        => context?.Model is { } entry && Applies(entry)
            ? _recorder.RemovedAsync(ResourceType, entry.ItemId, GetName(entry), GetSettings(entry), cancellationToken)
            : Task.CompletedTask;

    /// <summary>
    /// Gets whether the record is one whose access is recorded, such as an agent among profiles.
    /// </summary>
    /// <param name="entry">The record.</param>
    /// <returns>Whether it is.</returns>
    protected virtual bool Applies(T entry)
        => true;
}
