using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Tickets.Email.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// An event of Tickets E-mail: it has no settings and one outcome.
/// </summary>
public abstract class TicketEmailEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected TicketEmailEventActivity(IStringLocalizer stringLocalizer)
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
/// Starts when an e-mail address is mapped to a desk, changed or unmapped.
/// </summary>
public sealed class TicketEmailAddressChangedEvent : TicketEmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailAddressChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketEmailAddressChangedEvent(IStringLocalizer<TicketEmailAddressChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsEmailConstants.Events.AddressChanged;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Ticket E-mail Address Changed"];
}

/// <summary>
/// Starts when an e-mail opens a ticket or is added to one.
/// </summary>
public sealed class TicketEmailReceivedEvent : TicketEmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailReceivedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketEmailReceivedEvent(IStringLocalizer<TicketEmailReceivedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsEmailConstants.Events.EmailReceived;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Ticket E-mail Received"];
}

/// <summary>
/// Turns an e-mail address mapping on or off.
/// </summary>
public sealed class SetTicketEmailAddressEnabledTask : TaskActivity<SetTicketEmailAddressEnabledTask>
{
    private readonly ICatalogManager<TicketEmailAddress> _mappings;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetTicketEmailAddressEnabledTask"/> class.
    /// </summary>
    public SetTicketEmailAddressEnabledTask(ICatalogManager<TicketEmailAddress> mappings, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetTicketEmailAddressEnabledTask> stringLocalizer)
    {
        _mappings = mappings;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    private IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Tickets"];

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Ticket E-mail Address On or Off"];

    /// <summary>
    /// Gets or sets the mapping, by id or name (Liquid).
    /// </summary>
    public string Mapping
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets whether the mapping is to be on: <c>true</c> or <c>false</c> (Liquid).
    /// </summary>
    public string Enabled
    {
        get => GetProperty(() => "true");
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(Mapping, workflowContext);
        var mapping = string.IsNullOrEmpty(key)
            ? null
            : await _mappings.FindByIdAsync(key) ?? (await _mappings.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, key, StringComparison.OrdinalIgnoreCase));

        if (mapping is null)
        {
            return Outcome("NotFound");
        }

        mapping.Enabled = !bool.TryParse(await EvaluateAsync(Enabled, workflowContext), out var enabled) || enabled;
        await _mappings.UpdateAsync(mapping);
        workflowContext.LastResult = mapping.ItemId;

        return Outcome("Done");
    }

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
        => string.IsNullOrWhiteSpace(expression)
            ? null
            : (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();
}

/// <summary>
/// Shows a Tickets E-mail event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class TicketEmailEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : TicketEmailEventActivity
{
}

/// <summary>
/// Shows and edits <see cref="SetTicketEmailAddressEnabledTask"/>.
/// </summary>
public sealed class SetTicketEmailAddressEnabledTaskDisplayDriver : ActivityDisplayDriver<SetTicketEmailAddressEnabledTask, SetTicketEmailAddressEnabledTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<SetTicketEmailAddressEnabledTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetTicketEmailAddressEnabledTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SetTicketEmailAddressEnabledTaskDisplayDriver(IStringLocalizer<SetTicketEmailAddressEnabledTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(SetTicketEmailAddressEnabledTask activity, BuildEditorContext context)
        => Initialize<SetTicketEmailAddressEnabledTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(SetTicketEmailAddressEnabledTask activity, SetTicketEmailAddressEnabledTaskViewModel model)
    {
        model.Mapping = activity.Mapping;
        model.Enabled = activity.Enabled;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(SetTicketEmailAddressEnabledTaskViewModel model, SetTicketEmailAddressEnabledTask activity)
    {
        activity.Mapping = model.Mapping?.Trim();
        activity.Enabled = model.Enabled?.Trim();
    }
}

/// <summary>
/// Starts <see cref="TicketEmailAddressChangedEvent"/> after a mapping is saved or removed.
/// </summary>
internal sealed class TicketEmailAddressWorkflowHandler : CatalogEntryHandlerBase<TicketEmailAddress>
{
    public override Task CreatedAsync(CreatedContext<TicketEmailAddress> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<TicketEmailAddress> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<TicketEmailAddress> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Deleted");

    private static Task TriggerAsync(TicketEmailAddress mapping, string change)
    {
        var input = new Dictionary<string, object>
        {
            ["MappingId"] = mapping.ItemId,
            ["Name"] = mapping.Name,
            ["AddressId"] = mapping.AddressId,
            ["DeskId"] = mapping.DeskId,
            ["Enabled"] = mapping.Enabled,
            ["Change"] = change,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(TicketsEmailConstants.Events.AddressChanged, input, mapping.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts <see cref="TicketEmailReceivedEvent"/> once the e-mail is committed to its ticket.
/// </summary>
internal sealed class TicketEmailWorkflowObserver : ITicketEmailObserver
{
    public Task ReceivedAsync(ContentItem ticket, string addressId, string sender, TicketEmailKind kind, CancellationToken cancellationToken = default)
    {
        var part = ticket.GetOrCreate<TicketPart>();
        var input = new Dictionary<string, object>
        {
            ["TicketId"] = ticket.ContentItemId,
            ["Number"] = part?.Number,
            ["DeskId"] = part?.DeskId,
            ["AddressId"] = addressId,
            ["Sender"] = sender,
            ["Kind"] = kind.ToString(),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(TicketsEmailConstants.Events.EmailReceived, input, ticket.ContentItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes <see cref="TicketEmailAddressChangedEvent"/>.
/// </summary>
internal sealed class TicketEmailAddressChangedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => TicketsEmailConstants.Events.AddressChanged;

    protected override string DisplayText => "Ticket E-mail Address Changed";

    protected override string Description => "Starts when an e-mail address is mapped to a desk, changed or unmapped. Input: MappingId, Name, AddressId, DeskId, Enabled and Change (Created, Updated or Deleted).";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes <see cref="TicketEmailReceivedEvent"/>.
/// </summary>
internal sealed class TicketEmailReceivedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => TicketsEmailConstants.Events.EmailReceived;

    protected override string DisplayText => "Ticket E-mail Received";

    protected override string Description => "Starts when an e-mail opens a ticket or is added to one. Input: TicketId, Number, DeskId, AddressId, Sender and Kind (NewTicket, Reply, AgentReply, Note or FollowUp).";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes <see cref="SetTicketEmailAddressEnabledTask"/>.
/// </summary>
internal sealed class SetTicketEmailAddressEnabledTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SetTicketEmailAddressEnabledTask);

    protected override string DisplayText => "Set Ticket E-mail Address On or Off";

    protected override string Description => "Turns an e-mail address mapping on or off. When off, the address's mail reaches the messaging workspace.";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Mapping", WorkflowActivitySchemaBuilders.String("The mapping, by id or name. A plain string that supports Liquid."));
        yield return ("Enabled", WorkflowActivitySchemaBuilders.String("true to turn it on, false to turn it off. A plain string that supports Liquid."));
    }
}
