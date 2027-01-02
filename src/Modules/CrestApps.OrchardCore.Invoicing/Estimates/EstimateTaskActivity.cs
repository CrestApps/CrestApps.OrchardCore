using System.Reflection;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// A workflow task that runs a command on one estimate. Its fields are Liquid expressions. It ends with <c>Done</c>, with
/// <c>NotFound</c> when no estimate has the id, or with <c>Failed</c> when the command was refused, and writes the
/// estimate and the reasons to the workflow output under <see cref="OutputName"/> (<c>Estimate</c> when empty).
/// </summary>
/// <typeparam name="TActivity">The task type.</typeparam>
public abstract class EstimateTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimateTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="estimates">The estimate manager.</param>
    /// <param name="commands">The estimate commands.</param>
    /// <param name="expressionEvaluator">The evaluator of the Liquid fields.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected EstimateTaskActivity(IEstimateManager estimates, IEstimateCommandService commands, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        Estimates = estimates;
        Commands = commands;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <summary>
    /// Gets the estimate manager.
    /// </summary>
    protected IEstimateManager Estimates { get; }

    /// <summary>
    /// Gets the estimate commands.
    /// </summary>
    protected IEstimateCommandService Commands { get; }

    /// <inheritdoc />
    public override LocalizedString Category => S["Invoicing"];

    /// <summary>
    /// Gets or sets the id of the estimate, a Liquid expression.
    /// </summary>
    public string EstimateId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the name of the workflow output the task writes, read in Liquid as <c>Workflow.Output.Name</c>.
    /// </summary>
    public string OutputName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"]), new Outcome(S["Failed"])];

    /// <inheritdoc />
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var estimateId = await EvaluateAsync(EstimateId, workflowContext);
        var estimate = string.IsNullOrEmpty(estimateId) ? null : await Estimates.FindByIdAsync(estimateId);

        if (estimate is null)
        {
            return Outcome("NotFound");
        }

        var result = await RunAsync(estimate, workflowContext);
        var output = EstimateWorkflowInput.ToDictionary(result.Estimate ?? estimate);

        output["Errors"] = result.Errors.ToArray();
        workflowContext.Output[string.IsNullOrWhiteSpace(OutputName) ? "Estimate" : OutputName.Trim()] = output;

        return Outcome(result.Succeeded ? "Done" : "Failed");
    }

    /// <summary>
    /// Runs the task's command on the estimate.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="workflowContext">The workflow, for evaluating the other fields.</param>
    /// <returns>What the command did.</returns>
    protected abstract Task<EstimateCommandResult> RunAsync(Estimate estimate, WorkflowExecutionContext workflowContext);

    /// <summary>
    /// Evaluates a Liquid field.
    /// </summary>
    /// <param name="expression">The field.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The value, trimmed, or <see langword="null"/> when the field or its value is empty.</returns>
    protected async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }
}
