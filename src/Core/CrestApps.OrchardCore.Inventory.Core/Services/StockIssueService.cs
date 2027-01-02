using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The default <see cref="IStockIssueService"/>.
/// </summary>
public sealed class StockIssueService : IStockIssueService
{
    private readonly IInventoryService _inventory;
    private readonly IStockItemStore _items;
    private readonly IStockUnitTracker[] _trackers;
    private readonly IStockIssueObserver[] _observers;

    internal readonly IStringLocalizer S;

    public StockIssueService(
        IInventoryService inventory,
        IStockItemStore items,
        IEnumerable<IStockUnitTracker> trackers,
        IEnumerable<IStockIssueObserver> observers,
        IStringLocalizer<StockIssueService> stringLocalizer)
    {
        _inventory = inventory;
        _items = items;
        _trackers = trackers?.ToArray() ?? [];
        _observers = observers?.ToArray() ?? [];
        S = stringLocalizer;
    }

    public async Task<IReadOnlyList<string>> ValidateAsync(StockIssue issue, CancellationToken cancellationToken = default)
        => (await CheckAsync(issue, cancellationToken)).Errors;

    public async Task<StockIssueResult> IssueAsync(StockIssue issue, StockActor actor, CancellationToken cancellationToken = default)
    {
        var (item, errors) = await CheckAsync(issue, cancellationToken);

        if (errors.Count > 0)
        {
            return new StockIssueResult(item, [], errors);
        }

        if (!issue.StockAlreadyTaken)
        {
            if (issue.FromHold && !issue.IssuedFor.IsEmpty)
            {
                await _inventory.ReleaseForDemandAsync(issue.IssuedFor, item.ItemId, issue.Quantity, S["Issued."], cancellationToken);
            }

            var reference = issue.IssuedFor.IsEmpty ? (Kind: (string)null, Id: (string)null) : (issue.IssuedFor.Kind, issue.IssuedFor.Id);
            var consumed = await _inventory.ConsumeAsync(item.ItemId, issue.LocationId, issue.Quantity, reference.Kind, reference.Id, issue.Reason, actor, cancellationToken);

            if (!consumed.Succeeded)
            {
                return new StockIssueResult(item, [], [S["Only some of {0} are available at the location.", item.Title].Value]);
            }

            item = consumed.Item;
        }

        var units = new List<TrackedUnit>();

        foreach (var tracker in _trackers)
        {
            units.AddRange(await tracker.IssueAsync(item, issue, actor, cancellationToken));
        }

        var context = new StockIssueContext(issue, item, units, actor);

        foreach (var observer in _observers)
        {
            await observer.IssuedAsync(context, cancellationToken);
        }

        foreach (var tracker in _trackers)
        {
            await tracker.SaveAsync(units, cancellationToken);
        }

        return new StockIssueResult(item, units, []);
    }

    private async Task<(StockItem Item, IReadOnlyList<string> Errors)> CheckAsync(StockIssue issue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(issue);

        if (issue.Quantity <= 0)
        {
            return (null, [S["Say how many units to issue."].Value]);
        }

        if (string.IsNullOrEmpty(issue.StockItemId) || await _items.FindByIdAsync(issue.StockItemId, cancellationToken) is not { } item)
        {
            return (null, [S["The stock item doesn't exist."].Value]);
        }

        var errors = new List<string>();

        // Units sold already left the count; only their serial numbers or lots are checked.
        if (issue.StockAlreadyTaken)
        {
            foreach (var tracker in _trackers)
            {
                errors.AddRange(await tracker.ValidateIssueAsync(item, issue, cancellationToken));
            }

            return (item, errors);
        }

        var available = item.FindLevel(issue.LocationId)?.Available ?? 0;

        // Units held for the record being served are its own.
        if (issue.FromHold && !issue.IssuedFor.IsEmpty)
        {
            var location = string.IsNullOrEmpty(issue.LocationId) ? InventoryConstants.DefaultLocationId : issue.LocationId;

            available += (await _inventory.ListForDemandAsync(issue.IssuedFor, cancellationToken))
                .Where(hold => hold.Status == StockReservationStatus.Held && hold.StockItemId == item.ItemId && (string.IsNullOrEmpty(hold.LocationId) ? InventoryConstants.DefaultLocationId : hold.LocationId) == location)
                .Sum(hold => hold.Quantity);
        }

        if (available < issue.Quantity)
        {
            errors.Add(S["Only {0} of {1} are available at the location.", Math.Max(0, available), item.Title].Value);
        }

        foreach (var tracker in _trackers)
        {
            errors.AddRange(await tracker.ValidateIssueAsync(item, issue, cancellationToken));
        }

        return (item, errors);
    }
}
