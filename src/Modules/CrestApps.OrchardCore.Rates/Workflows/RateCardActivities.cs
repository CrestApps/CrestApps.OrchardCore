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
/// Starts a workflow when a rate card is added, changed, activated, retired or removed.
/// </summary>
public sealed class RateCardChangedEvent : RatesEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RateCardChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RateCardChangedEvent(IStringLocalizer<RateCardChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(RateCardChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Rate Card Changed"];
}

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

/// <summary>
/// Triggers <see cref="RateCardChangedEvent"/> after a card is saved or removed, telling an activation or a retirement
/// from another change by the status the card had when it was loaded.
/// </summary>
internal sealed class RateCardWorkflowHandler : CatalogEntryHandlerBase<RateCard>
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Activated = "Activated";
    public const string Retired = "Retired";
    public const string Deleted = "Deleted";

    private readonly Dictionary<string, RateCardStatus> _loaded = new(StringComparer.Ordinal);

    public override Task LoadedAsync(LoadedContext<RateCard> context, CancellationToken cancellationToken = default)
    {
        if (context.Model?.ItemId is { } id)
        {
            _loaded.TryAdd(id, context.Model.Status);
        }

        return Task.CompletedTask;
    }

    public override Task CreatedAsync(CreatedContext<RateCard> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, context.Model.Status == RateCardStatus.Active ? Activated : Created);

    public override Task UpdatedAsync(UpdatedContext<RateCard> context, CancellationToken cancellationToken = default)
    {
        var card = context.Model;
        var change = Updated;

        if (_loaded.TryGetValue(card.ItemId, out var before) && before != card.Status)
        {
            change = card.Status switch
            {
                RateCardStatus.Active => Activated,
                RateCardStatus.Retired => Retired,
                _ => Updated,
            };
        }

        _loaded[card.ItemId] = card.Status;

        return TriggerAsync(card, change);
    }

    public override Task DeletedAsync(DeletedContext<RateCard> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, Deleted);

    private static Task TriggerAsync(RateCard card, string change)
    {
        var input = new Dictionary<string, object>
        {
            ["RateCardId"] = card.ItemId,
            ["Name"] = card.Name,
            ["Currency"] = card.Currency,
            ["ScopeKind"] = card.ScopeKind,
            ["Scope"] = card.Scope.ToString(),
            ["Status"] = card.Status.ToString(),
            ["Change"] = change,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(RateCardChangedEvent), input, card.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes <see cref="RateCardChangedEvent"/> to CrestApps Recipes.
/// </summary>
internal sealed class RateCardChangedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RateCardChangedEvent);

    protected override string DisplayText => "Rate Card Changed";

    protected override string Description => "Starts when a rate card is added, changed, activated, retired or removed. Input: RateCardId, Name, Currency, ScopeKind, Scope, Status and Change (Created, Updated, Activated, Retired or Deleted). Rate cards hold bill rates only, never cost.";

    protected override string Category => "Rates";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes <see cref="SetRateCardStatusTask"/> to CrestApps Recipes.
/// </summary>
internal sealed class SetRateCardStatusTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SetRateCardStatusTask);

    protected override string DisplayText => "Set Rate Card Status";

    protected override string Description => "Activates a draft rate card or retires an active one. An activation that would overlap another active card of the same scope and currency is refused.";

    protected override string Category => "Rates";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("RateCard", WorkflowActivitySchemaBuilders.String("The rate card, by id or name. A plain string that supports Liquid."));
        yield return ("Status", WorkflowActivitySchemaBuilders.String("Active or Retired. A plain string that supports Liquid."));
    }
}
