using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Activates or retires a rate card, by its life cycle: a draft can be activated, an active card retired.
/// </summary>
public sealed class SetRateCardStatusTask : RatesTaskActivity<SetRateCardStatusTask>
{
    private readonly IRateCardManager _rateCards;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetRateCardStatusTask"/> class.
    /// </summary>
    public SetRateCardStatusTask(IRateCardManager rateCards, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetRateCardStatusTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _rateCards = rateCards;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Rate Card Status"];

    /// <summary>
    /// Gets or sets the card, by id or name. Supports Liquid.
    /// </summary>
    public string RateCard
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the status to move to: Active or Retired. Supports Liquid.
    /// </summary>
    public string Status
    {
        get => GetProperty(() => nameof(RateCardStatus.Active));
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(RateCard, workflowContext);
        var card = string.IsNullOrEmpty(key)
            ? null
            : await _rateCards.FindByIdAsync(key) ?? (await _rateCards.GetAllAsync()).FirstOrDefault(card => string.Equals(card.Name, key, StringComparison.OrdinalIgnoreCase));

        if (card is null)
        {
            return Outcome("NotFound");
        }

        var status = await EvaluateAsync(Status, workflowContext);
        IReadOnlyList<string> errors = string.Equals(status, nameof(RateCardStatus.Retired), StringComparison.OrdinalIgnoreCase)
            ? await _rateCards.RetireAsync(card)
            : await _rateCards.ActivateAsync(card);

        workflowContext.LastResult = errors.Count == 0 ? card.ItemId : string.Join(" ", errors);

        return Outcome(errors.Count == 0 ? "Done" : "Refused");
    }
}
