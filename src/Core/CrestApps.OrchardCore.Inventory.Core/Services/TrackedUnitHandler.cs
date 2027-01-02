using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Stamps and checks tracked units: a number, units, and one serial number per stock item.
/// </summary>
internal sealed class TrackedUnitHandler : CatalogEntryHandlerBase<TrackedUnit>
{
    private readonly TrackedUnitStore _store;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public TrackedUnitHandler(TrackedUnitStore store, IClock clock, IStringLocalizer<TrackedUnitHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializedAsync(InitializedContext<TrackedUnit> context, CancellationToken cancellationToken = default)
    {
        context.Model.ReceivedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override Task InitializingAsync(InitializingContext<TrackedUnit> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    public override Task UpdatingAsync(UpdatingContext<TrackedUnit> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task ValidatingAsync(ValidatingContext<TrackedUnit> context, CancellationToken cancellationToken = default)
    {
        var unit = context.Model;

        unit.Number = StringTruncation.TruncateOrNull(unit.Number?.Trim(), SerialNumberText.MaxLength);
        unit.LocationId = string.IsNullOrWhiteSpace(unit.LocationId) ? InventoryConstants.DefaultLocationId : unit.LocationId.Trim();
        unit.Issues ??= [];
        unit.Moves ??= [];

        if (unit.Kind == StockTracking.None)
        {
            context.Result.Fail(new ValidationResult(S["Say whether it is a serial number or a lot."], [nameof(TrackedUnit.Kind)]));
        }

        if (string.IsNullOrEmpty(unit.StockItemId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the stock item."], [nameof(TrackedUnit.StockItemId)]));
        }

        if (unit.Number is null)
        {
            context.Result.Fail(new ValidationResult(S["Enter the serial or lot number."], [nameof(TrackedUnit.Number)]));
        }

        if (unit.Quantity <= 0 || (unit.Kind == StockTracking.Serial && unit.Quantity != 1))
        {
            context.Result.Fail(new ValidationResult(S["A serial number is one unit; a lot has one unit or more."], [nameof(TrackedUnit.Quantity)]));
        }

        if (unit.Issued < 0 || unit.Issued > unit.Quantity)
        {
            context.Result.Fail(new ValidationResult(S["More units were issued than were received."], [nameof(TrackedUnit.Issued)]));
        }

        unit.Status = unit.Issued >= unit.Quantity ? TrackedUnitStatus.Issued : TrackedUnitStatus.InStock;

        if (unit.Kind == StockTracking.Serial && unit.Number is not null &&
            await _store.FindSerialAsync(unit.StockItemId, unit.Number, cancellationToken) is { } other && other.ItemId != unit.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["The serial number {0} of {1} is already recorded.", unit.Number, unit.Title ?? unit.StockItemId], [nameof(TrackedUnit.Number)]));
        }
    }
}
