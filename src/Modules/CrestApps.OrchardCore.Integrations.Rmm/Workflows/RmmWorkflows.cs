using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// An event of the RMM integration: it has no settings and one outcome.
/// </summary>
public abstract class RmmEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RmmEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected RmmEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>Gets the string localizer.</summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Integrations"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>Starts when an RMM alert opens a ticket.</summary>
public sealed class RmmAlertRaisedEvent(IStringLocalizer<RmmAlertRaisedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmAlertRaisedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Alert Raised"];
}

/// <summary>Starts when an RMM alert clears.</summary>
public sealed class RmmAlertClearedEvent(IStringLocalizer<RmmAlertClearedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmAlertClearedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Alert Cleared"];
}

/// <summary>Starts when a connection's devices were synced.</summary>
public sealed class RmmDevicesSyncedEvent(IStringLocalizer<RmmDevicesSyncedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmDevicesSyncedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Devices Synced"];
}

/// <summary>Starts when an RMM connection is added, changed or removed.</summary>
public sealed class RmmConnectionChangedEvent(IStringLocalizer<RmmConnectionChangedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmConnectionChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Connection Changed"];
}

/// <summary>Starts when an RMM account mapping is added, changed or removed.</summary>
public sealed class RmmAccountMappingChangedEvent(IStringLocalizer<RmmAccountMappingChangedEvent> stringLocalizer) : RmmEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(RmmAccountMappingChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["RMM Account Mapping Changed"];
}

/// <summary>
/// A task of the RMM integration whose settings are Liquid strings.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class RmmTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;
    private readonly RmmConnectionStore _connections;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmTaskActivity{TActivity}"/> class.
    /// </summary>
    protected RmmTaskActivity(RmmConnectionStore connections, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _connections = connections;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>Gets the string localizer.</summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Integrations"];

    /// <summary>Gets or sets the connection, by id or name (Liquid).</summary>
    public string Connection
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <summary>
    /// Evaluates a Liquid setting.
    /// </summary>
    /// <param name="expression">The setting.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when empty.</returns>
    protected async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// Finds the task's connection.
    /// </summary>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The connection, or <see langword="null"/>.</returns>
    protected async Task<RmmConnection> FindConnectionAsync(WorkflowExecutionContext workflowContext)
    {
        var key = await EvaluateAsync(Connection, workflowContext);

        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        return await _connections.FindByIdAsync(key)
            ?? (await _connections.GetAllAsync()).FirstOrDefault(connection => string.Equals(connection.Name, key, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Syncs a connection's devices now.
/// </summary>
public sealed class SyncRmmDevicesTask : RmmTaskActivity<SyncRmmDevicesTask>
{
    private readonly IRmmSyncService _sync;

    /// <summary>
    /// Initializes a new instance of the <see cref="SyncRmmDevicesTask"/> class.
    /// </summary>
    public SyncRmmDevicesTask(IRmmSyncService sync, RmmConnectionStore connections, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SyncRmmDevicesTask> stringLocalizer)
        : base(connections, expressionEvaluator, stringLocalizer)
    {
        _sync = sync;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Sync RMM Devices"];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (await FindConnectionAsync(workflowContext) is not { } connection)
        {
            return Outcome("NotFound");
        }

        var result = await _sync.SyncAsync(connection);

        if (!result.Succeeded)
        {
            workflowContext.LastResult = result.Error;

            return Outcome("Refused");
        }

        workflowContext.LastResult = result.Devices.Count;

        return Outcome("Done");
    }
}

/// <summary>
/// Maps an organization of an RMM tool to an account, or changes its mapping.
/// </summary>
public sealed class MapRmmOrganizationTask : RmmTaskActivity<MapRmmOrganizationTask>
{
    private readonly RmmAccountMappingStore _mappings;
    private readonly ICatalogManager<RmmAccountMapping> _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="MapRmmOrganizationTask"/> class.
    /// </summary>
    public MapRmmOrganizationTask(RmmAccountMappingStore mappings, ICatalogManager<RmmAccountMapping> manager, RmmConnectionStore connections, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MapRmmOrganizationTask> stringLocalizer)
        : base(connections, expressionEvaluator, stringLocalizer)
    {
        _mappings = mappings;
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Map RMM Organization"];

    /// <summary>Gets or sets the organization's id in the tool (Liquid).</summary>
    public string Organization
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the account's id (Liquid).</summary>
    public string Account
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the desk's id, or empty for the connection's (Liquid).</summary>
    public string Desk
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (await FindConnectionAsync(workflowContext) is not { } connection)
        {
            return Outcome("NotFound");
        }

        var organization = await EvaluateAsync(Organization, workflowContext);
        var mapping = await _mappings.FindAsync(connection.ItemId, organization);
        var isNew = mapping is null;

        mapping ??= await _manager.NewAsync();
        mapping.ConnectionId = connection.ItemId;
        mapping.ExternalOrganizationId = organization;
        mapping.AccountId = await EvaluateAsync(Account, workflowContext);
        mapping.DeskId = await EvaluateAsync(Desk, workflowContext);

        var validation = await _manager.ValidateAsync(mapping);

        if (!validation.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));

            return Outcome("Refused");
        }

        if (isNew)
        {
            await _manager.CreateAsync(mapping);
        }
        else
        {
            await _manager.UpdateAsync(mapping);
        }

        workflowContext.LastResult = mapping.ItemId;

        return Outcome("Done");
    }
}

/// <summary>
/// Shows an RMM event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class RmmEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : RmmEventActivity
{
}

/// <summary>
/// Shows and edits an RMM task: the settings the task and <see cref="RmmTaskViewModel"/> share by name.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class RmmTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, RmmTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<RmmTaskDisplayDriver<TActivity>>("Settings");

    private static readonly PropertyInfo[] _modelProperties = typeof(RmmTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RmmTaskDisplayDriver(IStringLocalizer<RmmTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<RmmTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, RmmTaskViewModel model)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { } source)
            {
                property.SetValue(model, source.GetValue(activity));
            }
        }
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(RmmTaskViewModel model, TActivity activity)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { CanWrite: true } target)
            {
                target.SetValue(activity, property.GetValue(model));
            }
        }
    }
}

/// <summary>
/// The settings of the RMM tasks; each task uses the ones it has.
/// </summary>
public class RmmTaskViewModel
{
    /// <summary>Gets or sets the connection, by id or name.</summary>
    public string Connection { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string Organization { get; set; }

    /// <summary>Gets or sets the account's id.</summary>
    public string Account { get; set; }

    /// <summary>Gets or sets the desk's id.</summary>
    public string Desk { get; set; }
}

/// <summary>
/// Starts an RMM event after the current unit of work.
/// </summary>
internal static class RmmWorkflowTrigger
{
    public static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));

    public static Dictionary<string, object> Of(RmmAlert alert)
        => new()
        {
            ["AlertId"] = alert.ItemId,
            ["ConnectionId"] = alert.ConnectionId,
            ["AlertKey"] = alert.AlertKey,
            ["TicketId"] = alert.TicketId,
            ["AccountId"] = alert.AccountId,
            ["DeviceName"] = alert.DeviceName,
            ["Severity"] = alert.Severity,
            ["Title"] = alert.Title,
            ["Status"] = alert.Status.ToString(),
            ["Resolved"] = alert.Resolved,
        };
}

/// <summary>
/// Starts the alert and sync events once each change is saved.
/// </summary>
internal sealed class RmmWorkflowObserver : IRmmObserver
{
    public Task AlertRaisedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmAlertRaisedEvent), RmmWorkflowTrigger.Of(alert), alert.TicketId);

        return Task.CompletedTask;
    }

    public Task AlertClearedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmAlertClearedEvent), RmmWorkflowTrigger.Of(alert), alert.TicketId);

        return Task.CompletedTask;
    }

    public Task DevicesSyncedAsync(RmmConnection connection, RmmSyncResult result, CancellationToken cancellationToken = default)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmDevicesSyncedEvent), new Dictionary<string, object>
        {
            ["ConnectionId"] = connection.ItemId,
            ["Name"] = connection.Name,
            ["Devices"] = result.Devices.Count,
            ["Unmapped"] = result.Unmapped,
            ["Error"] = result.Error,
        }, connection.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts <see cref="RmmConnectionChangedEvent"/> when a connection is added, changed or removed.
/// </summary>
internal sealed class RmmConnectionWorkflowHandler : CatalogEntryHandlerBase<RmmConnection>
{
    public override Task CreatedAsync(CreatedContext<RmmConnection> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<RmmConnection> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<RmmConnection> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(RmmConnection connection, string change)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmConnectionChangedEvent), new Dictionary<string, object>
        {
            ["ConnectionId"] = connection.ItemId,
            ["Name"] = connection.Name,
            ["Provider"] = connection.Provider,
            ["Enabled"] = connection.Enabled,
            ["Change"] = change,
        }, connection.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts <see cref="RmmAccountMappingChangedEvent"/> when a mapping is added, changed or removed.
/// </summary>
internal sealed class RmmAccountMappingWorkflowHandler : CatalogEntryHandlerBase<RmmAccountMapping>
{
    public override Task CreatedAsync(CreatedContext<RmmAccountMapping> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<RmmAccountMapping> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<RmmAccountMapping> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(RmmAccountMapping mapping, string change)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmAccountMappingChangedEvent), new Dictionary<string, object>
        {
            ["MappingId"] = mapping.ItemId,
            ["ConnectionId"] = mapping.ConnectionId,
            ["Organization"] = mapping.ExternalOrganizationId,
            ["AccountId"] = mapping.AccountId,
            ["DeskId"] = mapping.DeskId,
            ["Change"] = change,
        }, mapping.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes an RMM event, which has no settings, to CrestApps Recipes.
/// </summary>
internal abstract class RmmEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Integrations";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes an RMM task to CrestApps Recipes.
/// </summary>
internal abstract class RmmTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Integrations";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}

internal sealed class RmmAlertRaisedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmAlertRaisedEvent);

    protected override string DisplayText => "RMM Alert Raised";

    protected override string Description => "Starts when an RMM alert opens a ticket. Input: AlertId, ConnectionId, AlertKey, TicketId, AccountId, DeviceName, Severity, Title, Status and Resolved.";
}

internal sealed class RmmAlertClearedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmAlertClearedEvent);

    protected override string DisplayText => "RMM Alert Cleared";

    protected override string Description => "Starts when an RMM alert clears. Input: AlertId, ConnectionId, AlertKey, TicketId, AccountId, DeviceName, Severity, Title, Status and Resolved (whether its ticket was solved).";
}

internal sealed class RmmDevicesSyncedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmDevicesSyncedEvent);

    protected override string DisplayText => "RMM Devices Synced";

    protected override string Description => "Starts when a connection's devices were synced. Input: ConnectionId, Name, Devices, Unmapped and Error.";
}

internal sealed class RmmConnectionChangedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmConnectionChangedEvent);

    protected override string DisplayText => "RMM Connection Changed";

    protected override string Description => "Starts when an RMM connection is added, changed or removed. Input: ConnectionId, Name, Provider, Enabled and Change (Created, Updated or Deleted).";
}

internal sealed class RmmAccountMappingChangedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmAccountMappingChangedEvent);

    protected override string DisplayText => "RMM Account Mapping Changed";

    protected override string Description => "Starts when an RMM account mapping is added, changed or removed. Input: MappingId, ConnectionId, Organization, AccountId, DeskId and Change (Created, Updated or Deleted).";
}

internal sealed class SyncRmmDevicesTaskSchema : RmmTaskSchema
{
    public override string Name => nameof(SyncRmmDevicesTask);

    protected override string DisplayText => "Sync RMM Devices";

    protected override string Description => "Syncs a connection's devices now.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Connection", Text("The connection, by id or name.")),
        ];
}

internal sealed class MapRmmOrganizationTaskSchema : RmmTaskSchema
{
    public override string Name => nameof(MapRmmOrganizationTask);

    protected override string DisplayText => "Map RMM Organization";

    protected override string Description => "Maps an organization of an RMM tool to an account, or changes its mapping.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Connection", Text("The connection, by id or name.")),
            ("Organization", Text("The organization's id in the tool.")),
            ("Account", Text("The account's id.")),
            ("Desk", Text("The desk's id; empty for the connection's desk.")),
        ];
}
