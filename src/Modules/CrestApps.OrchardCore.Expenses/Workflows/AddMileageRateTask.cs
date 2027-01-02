using System.Globalization;
using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Adds a mileage rate that takes effect on a day.
/// </summary>
public sealed class AddMileageRateTask : ExpensesTaskActivity<AddMileageRateTask>
{
    private readonly ICatalogManager<MileageRate> _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="AddMileageRateTask"/> class.
    /// </summary>
    public AddMileageRateTask(ICatalogManager<MileageRate> manager, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<AddMileageRateTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Add Mileage Rate"];

    /// <summary>Gets or sets the rate's name (Liquid).</summary>
    public string RateName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the rate per unit (Liquid).</summary>
    public string Rate
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the currency (Liquid).</summary>
    public string Currency
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the first day, yyyy-MM-dd (Liquid).</summary>
    public string EffectiveFrom
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (!decimal.TryParse(await EvaluateAsync(Rate, workflowContext), NumberStyles.Number, CultureInfo.InvariantCulture, out var rate)
            || !DateOnly.TryParseExact(await EvaluateAsync(EffectiveFrom, workflowContext), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
        {
            return Outcome("Refused");
        }

        var mileageRate = await _manager.NewAsync();
        mileageRate.Name = await EvaluateAsync(RateName, workflowContext);
        mileageRate.RatePerUnit = rate;
        mileageRate.Currency = await EvaluateAsync(Currency, workflowContext);
        mileageRate.EffectiveFrom = from;

        var validation = await _manager.ValidateAsync(mileageRate);

        if (!validation.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));

            return Outcome("Refused");
        }

        await _manager.CreateAsync(mileageRate);
        workflowContext.LastResult = mileageRate.ItemId;

        return Outcome("Done");
    }
}
