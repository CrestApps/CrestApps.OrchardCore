using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Agreements.Workflows;

/// <summary>
/// A workflow event about an agreement type.
/// </summary>
public abstract class AgreementTypeEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypeEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    protected AgreementTypeEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Agreements"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");

    /// <summary>
    /// Gives the workflow input of an agreement type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The input.</returns>
    public static Dictionary<string, object> Input(AgreementType type)
        => new()
        {
            ["AgreementTypeId"] = type.ItemId,
            ["Name"] = type.Name,
            ["Kind"] = type.Kind,
            ["TermMonths"] = type.TermMonths,
            ["Currency"] = type.Currency,
            ["Enabled"] = type.Enabled,
        };
}

/// <summary>
/// Starts when an agreement type is created.
/// </summary>
public sealed class AgreementTypeCreatedEvent : AgreementTypeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypeCreatedEvent"/> class.
    /// </summary>
    public AgreementTypeCreatedEvent(IStringLocalizer<AgreementTypeCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(AgreementTypeCreatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Type Created"];
}

/// <summary>
/// Starts when an agreement type is changed.
/// </summary>
public sealed class AgreementTypeUpdatedEvent : AgreementTypeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypeUpdatedEvent"/> class.
    /// </summary>
    public AgreementTypeUpdatedEvent(IStringLocalizer<AgreementTypeUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(AgreementTypeUpdatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Type Updated"];
}

/// <summary>
/// Starts when an agreement type is deleted.
/// </summary>
public sealed class AgreementTypeDeletedEvent : AgreementTypeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypeDeletedEvent"/> class.
    /// </summary>
    public AgreementTypeDeletedEvent(IStringLocalizer<AgreementTypeDeletedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(AgreementTypeDeletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Type Deleted"];
}

/// <summary>
/// The display driver of the agreement type events, which have no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class AgreementTypeEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AgreementTypeEventActivity
{
}

/// <summary>
/// Starts the agreement type workflows when a type is created, changed or deleted.
/// </summary>
public sealed class AgreementTypeWorkflowHandler : CatalogEntryHandlerBase<AgreementType>
{
    /// <inheritdoc/>
    public override Task CreatedAsync(CreatedContext<AgreementType> context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(AgreementTypeCreatedEvent), context.Model);

    /// <inheritdoc/>
    public override Task UpdatedAsync(UpdatedContext<AgreementType> context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(AgreementTypeUpdatedEvent), context.Model);

    /// <inheritdoc/>
    public override Task DeletedAsync(DeletedContext<AgreementType> context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(AgreementTypeDeletedEvent), context.Model);

    private static Task TriggerAsync(string name, AgreementType type)
    {
        var input = AgreementTypeEventActivity.Input(type);
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, type.ItemId));

        return Task.CompletedTask;
    }
}
