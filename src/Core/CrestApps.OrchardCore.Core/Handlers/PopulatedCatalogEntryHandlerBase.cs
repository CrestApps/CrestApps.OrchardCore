using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;

namespace CrestApps.OrchardCore.Core.Handlers;

/// <summary>
/// Base handler of a catalog entry that keeps no audit trail of its own: it applies the JSON a recipe, an import or a tool
/// gives onto the entry, when the entry is created and when it is updated. Without it, a <c>CatalogRecipeStep</c> creates
/// empty entries and its updates change nothing. Use <see cref="AuditedCatalogEntryHandlerBase{T}"/> for an entry that
/// records who made it.
/// </summary>
/// <typeparam name="T">The catalog entry type.</typeparam>
public abstract class PopulatedCatalogEntryHandlerBase<T> : CatalogEntryHandlerBase<T>
    where T : CatalogItem
{
    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<T> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<T> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }
}
