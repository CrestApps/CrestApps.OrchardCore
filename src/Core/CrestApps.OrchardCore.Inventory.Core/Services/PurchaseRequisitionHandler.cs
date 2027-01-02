using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Numbering;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Numbers, stamps and checks purchase requisitions.
/// </summary>
internal sealed class PurchaseRequisitionHandler : CatalogEntryHandlerBase<PurchaseRequisition>
{
    /// <summary>
    /// The most lines a requisition holds.
    /// </summary>
    public const int MaxLines = 200;

    private readonly INumberSeries _numberSeries;
    private readonly IStockItemStore _items;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public PurchaseRequisitionHandler(INumberSeries numberSeries, IStockItemStore items, IClock clock, IStringLocalizer<PurchaseRequisitionHandler> stringLocalizer)
    {
        _numberSeries = numberSeries;
        _items = items;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializedAsync(InitializedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task CreatingAsync(CreatingContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        // Every line has an id, even one created without being checked first, so purchase order lines can name it.
        foreach (var line in context.Model.Lines ?? [])
        {
            line.LineId = string.IsNullOrWhiteSpace(line.LineId) ? UniqueId.GenerateId() : line.LineId;
        }

        if (string.IsNullOrWhiteSpace(context.Model.Number))
        {
            context.Model.Number = (await _numberSeries.NextAsync(InventoryConstants.RequisitionNumberSeries, null, cancellationToken)).Text;
        }
    }

    public override Task InitializingAsync(InitializingContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    public override Task UpdatingAsync(UpdatingContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task ValidatingAsync(ValidatingContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        var requisition = context.Model;

        requisition.Title = StringTruncation.TruncateOrNull(requisition.Title?.Trim(), PurchaseRequisitionIndexProvider.TitleLength);
        requisition.Currency = string.IsNullOrWhiteSpace(requisition.Currency) ? null : requisition.Currency.Trim().ToUpperInvariant();
        requisition.LocationId = string.IsNullOrWhiteSpace(requisition.LocationId) ? InventoryConstants.DefaultLocationId : requisition.LocationId.Trim();
        requisition.Lines ??= [];

        if (string.IsNullOrWhiteSpace(requisition.Title))
        {
            context.Result.Fail(new ValidationResult(S["Say what the stock is for."], [nameof(PurchaseRequisition.Title)]));
        }

        if (requisition.Lines.Count > MaxLines)
        {
            context.Result.Fail(new ValidationResult(S["A requisition holds at most {0} lines.", MaxLines], [nameof(PurchaseRequisition.Lines)]));
        }

        foreach (var line in requisition.Lines)
        {
            line.LineId = string.IsNullOrWhiteSpace(line.LineId) ? UniqueId.GenerateId() : line.LineId.Trim();

            if (line.Quantity <= 0)
            {
                context.Result.Fail(new ValidationResult(S["Enter how many of {0} to buy, or remove it.", line.Title ?? line.StockItemId], [nameof(PurchaseRequisition.Lines)]));
            }

            if (line.UnitCost < 0)
            {
                context.Result.Fail(new ValidationResult(S["A cost can't be negative."], [nameof(PurchaseRequisition.Lines)]));
            }

            if (string.IsNullOrEmpty(line.StockItemId) || await _items.FindByIdAsync(line.StockItemId, cancellationToken) is not { } item)
            {
                context.Result.Fail(new ValidationResult(S["The item {0} isn't counted in stock.", line.Title ?? line.StockItemId ?? string.Empty], [nameof(PurchaseRequisition.Lines)]));

                continue;
            }

            line.Title ??= item.Title;
            line.Sku ??= item.Sku;
        }

        if (requisition.Lines.Select(line => line.LineId).Distinct(StringComparer.Ordinal).Count() != requisition.Lines.Count)
        {
            context.Result.Fail(new ValidationResult(S["Two lines have the same id."], [nameof(PurchaseRequisition.Lines)]));
        }
    }
}
