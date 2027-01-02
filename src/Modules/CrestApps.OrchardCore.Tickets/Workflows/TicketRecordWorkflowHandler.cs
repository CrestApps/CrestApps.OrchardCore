using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Workflows;

/// <summary>
/// Starts a record's Created, Updated and Deleted workflow events after the work commits.
/// </summary>
/// <typeparam name="T">The record.</typeparam>
public abstract class TicketRecordWorkflowHandler<T> : CatalogEntryHandlerBase<T>
    where T : CatalogItem
{
    /// <summary>
    /// Gets the name of the event started when a record is created.
    /// </summary>
    protected abstract string CreatedEvent { get; }

    /// <summary>
    /// Gets the name of the event started when a record changes.
    /// </summary>
    protected abstract string UpdatedEvent { get; }

    /// <summary>
    /// Gets the name of the event started when a record is deleted.
    /// </summary>
    protected abstract string DeletedEvent { get; }

    /// <summary>
    /// Gets the input of a record's events.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The input.</returns>
    protected abstract Dictionary<string, object> Input(T record);

    /// <inheritdoc/>
    public override Task CreatedAsync(CreatedContext<T> context, CancellationToken cancellationToken = default)
        => TriggerAsync(CreatedEvent, context.Model);

    /// <inheritdoc/>
    public override Task UpdatedAsync(UpdatedContext<T> context, CancellationToken cancellationToken = default)
        => TriggerAsync(UpdatedEvent, context.Model);

    /// <inheritdoc/>
    public override Task DeletedAsync(DeletedContext<T> context, CancellationToken cancellationToken = default)
        => TriggerAsync(DeletedEvent, context.Model);

    private Task TriggerAsync(string name, T record)
    {
        var input = Input(record);

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, record.ItemId));

        return Task.CompletedTask;
    }
}
