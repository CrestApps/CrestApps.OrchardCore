using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Workflows;

/// <summary>
/// A workflow event about one of the service desk's own records (a ticket template, a recurring schedule, an escalation
/// chain): it was created, changed or deleted, or something happened to it. Its input names the record.
/// </summary>
public abstract class TicketRecordEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketRecordEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected TicketRecordEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Tickets"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// Shows a service desk record event in the workflow editor; it has nothing to set.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class TicketRecordEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : TicketRecordEventActivity
{
}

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
