using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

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
