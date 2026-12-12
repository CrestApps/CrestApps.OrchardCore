using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Starts when a work role is added, changed or removed.
/// </summary>
public sealed class WorkRoleChangedEvent : RatesEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkRoleChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkRoleChangedEvent(IStringLocalizer<WorkRoleChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(WorkRoleChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Work Role Changed"];
}

/// <summary>
/// Turns a work role on or off.
/// </summary>
public sealed class SetWorkRoleActiveTask : RatesTaskActivity<SetWorkRoleActiveTask>
{
    private readonly IWorkRoleManager _workRoles;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetWorkRoleActiveTask"/> class.
    /// </summary>
    public SetWorkRoleActiveTask(IWorkRoleManager workRoles, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetWorkRoleActiveTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _workRoles = workRoles;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Work Role Active"];

    /// <summary>
    /// Gets or sets the work role, by id or code (Liquid).
    /// </summary>
    public string WorkRole
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets whether the role is to be on: <c>true</c> or <c>false</c> (Liquid).
    /// </summary>
    public string Active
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
        var key = await EvaluateAsync(WorkRole, workflowContext);
        var role = string.IsNullOrEmpty(key) ? null : await _workRoles.FindByIdAsync(key) ?? await _workRoles.FindByCodeAsync(key);

        if (role is null)
        {
            return Outcome("NotFound");
        }

        role.Active = !bool.TryParse(await EvaluateAsync(Active, workflowContext), out var active) || active;
        await _workRoles.UpdateAsync(role);
        workflowContext.LastResult = role.ItemId;

        return Outcome("Done");
    }
}

/// <summary>
/// Starts <see cref="WorkRoleChangedEvent"/> after a work role is saved or removed.
/// </summary>
internal sealed class WorkRoleWorkflowHandler : CatalogEntryHandlerBase<WorkRole>
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Deleted = "Deleted";

    public override Task CreatedAsync(CreatedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, Created);

    public override Task UpdatedAsync(UpdatedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, Updated);

    public override Task DeletedAsync(DeletedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, Deleted);

    private static Task TriggerAsync(WorkRole role, string change)
    {
        var input = new Dictionary<string, object>
        {
            ["WorkRoleId"] = role.ItemId,
            ["Code"] = role.Code,
            ["Name"] = role.Name,
            ["Active"] = role.Active,
            ["Change"] = change,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(WorkRoleChangedEvent), input, role.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes <see cref="WorkRoleChangedEvent"/>.
/// </summary>
internal sealed class WorkRoleChangedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(WorkRoleChangedEvent);

    protected override string DisplayText => "Work Role Changed";

    protected override string Description => "Starts when a work role is added, changed or removed. Input: WorkRoleId, Code, Name, Active and Change (Created, Updated or Deleted).";

    protected override string Category => "Rates";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes <see cref="SetWorkRoleActiveTask"/>.
/// </summary>
internal sealed class SetWorkRoleActiveTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SetWorkRoleActiveTask);

    protected override string DisplayText => "Set Work Role Active";

    protected override string Description => "Turns a work role on or off. A role turned off can't be chosen for new work and cards, and still prices what has it.";

    protected override string Category => "Rates";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("WorkRole", WorkflowActivitySchemaBuilders.String("The work role, by id or code. A plain string that supports Liquid."));
        yield return ("Active", WorkflowActivitySchemaBuilders.String("true to turn the role on, false to turn it off. A plain string that supports Liquid."));
    }
}
