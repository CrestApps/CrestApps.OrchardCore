using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Rates.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Rates.Workflows;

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
