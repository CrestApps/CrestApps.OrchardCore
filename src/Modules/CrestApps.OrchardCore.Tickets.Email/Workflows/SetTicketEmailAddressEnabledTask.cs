using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Models;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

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
