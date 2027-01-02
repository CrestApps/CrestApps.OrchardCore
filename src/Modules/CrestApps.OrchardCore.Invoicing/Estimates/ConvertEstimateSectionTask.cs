using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Turns a section of an accepted estimate into another record, such as an order or a project, once. A target that makes
/// nothing ends the task with <c>Failed</c>; the failure is recorded on the estimate.
/// </summary>
public sealed class ConvertEstimateSectionTask : EstimateTaskActivity<ConvertEstimateSectionTask>
{
    public ConvertEstimateSectionTask(IEstimateManager estimates, IEstimateCommandService commands, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ConvertEstimateSectionTask> stringLocalizer)
        : base(estimates, commands, expressionEvaluator, stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Convert Estimate Section"];

    /// <summary>
    /// Gets or sets the id of the section, a Liquid expression.
    /// </summary>
    public string SectionId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets what to make, such as <c>Order</c>, a Liquid expression; empty for the one the section names.
    /// </summary>
    public string Target
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    protected override async Task<EstimateCommandResult> RunAsync(Estimate estimate, WorkflowExecutionContext workflowContext)
    {
        var result = await Commands.ConvertSectionAsync(estimate.ItemId, await EvaluateAsync(SectionId, workflowContext), await EvaluateAsync(Target, workflowContext));

        if (result.Succeeded && result.Conversion is { Status: EstimateConversionStatus.Failed } failed)
        {
            result.Fail(failed.Error);
        }

        return result;
    }
}
