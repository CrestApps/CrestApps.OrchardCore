using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Units leaving stock for a record: delivered for a purchase requisition, fitted for a ticket, handed to a customer.
/// </summary>
public sealed class StockIssue
{
    /// <summary>
    /// Gets or sets the stock item.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the location the units leave; <see langword="null"/> is the default location.
    /// </summary>
    public string LocationId { get; set; }

    /// <summary>
    /// Gets or sets how many units.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets the serial numbers of the units, one per unit, for a serialized item.
    /// </summary>
    public IReadOnlyList<string> SerialNumbers { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a serialized item given no serial numbers takes the units received first at the location,
    /// for an issue nobody picks the units of, such as an order picked up at the counter.
    /// </summary>
    public bool PickOldestFirst { get; set; }

    /// <summary>
    /// Gets or sets the lot the units come from, or <see langword="null"/> to take the oldest lots first.
    /// </summary>
    public string LotNumber { get; set; }

    /// <summary>
    /// Gets or sets the record the units are issued for, such as a purchase requisition.
    /// </summary>
    public RecordRef IssuedFor { get; set; }

    /// <summary>
    /// Gets or sets the line of <see cref="IssuedFor"/>, such as the order line sold, or <see langword="null"/>.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets the customer account the units go to, or <see langword="null"/>.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the user id of the customer the units go to when there's no account, such as the buyer of an order,
    /// or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets whether the units already left the count on hand, such as units sold when their order was paid:
    /// only their serial numbers or lots are issued, and the count isn't taken again.
    /// </summary>
    public bool StockAlreadyTaken { get; set; }

    /// <summary>
    /// Gets or sets whether the units held for <see cref="IssuedFor"/> are used first: they are let go, then issued.
    /// </summary>
    public bool FromHold { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}

/// <summary>
/// What an issue did.
/// </summary>
/// <param name="Item">The stock item.</param>
/// <param name="Units">The tracked units issued, when the item is tracked.</param>
/// <param name="Errors">Why the issue was refused; nothing was changed when there is a reason.</param>
public sealed record StockIssueResult(StockItem Item, IReadOnlyList<TrackedUnit> Units, IReadOnlyList<string> Errors)
{
    /// <summary>
    /// Gets whether the units were issued.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
/// Issues units from stock. Everything is checked before anything changes, in the caller's unit of work; stock items
/// and tracked units are concurrency-checked, so a second issue racing the first fails when it is committed.
/// </summary>
public interface IStockIssueService
{
    /// <summary>
    /// Checks an issue without changing anything.
    /// </summary>
    /// <param name="issue">The issue.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it would be refused, or nothing.</returns>
    Task<IReadOnlyList<string>> ValidateAsync(StockIssue issue, CancellationToken cancellationToken = default);

    /// <summary>
    /// Issues units: they leave stock with a <see cref="StockMovementKind.Consumed"/> movement naming the record they
    /// are for, their serial numbers or lots are marked issued, and the issue observers hear about it.
    /// </summary>
    /// <param name="issue">The issue.</param>
    /// <param name="actor">Who issues them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was issued, or why it was refused.</returns>
    Task<StockIssueResult> IssueAsync(StockIssue issue, StockActor actor, CancellationToken cancellationToken = default);
}

/// <summary>
/// Tells units of tracked items apart when they are issued: the Serial and Lot Tracking feature registers one.
/// </summary>
public interface IStockUnitTracker
{
    /// <summary>
    /// Checks the serial numbers or lots of an issue.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="issue">The issue.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it would be refused, or nothing.</returns>
    Task<IReadOnlyList<string>> ValidateIssueAsync(StockItem item, StockIssue issue, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the serial numbers or lots of an issue issued, and returns them; they are saved after the observers ran.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="issue">The issue.</param>
    /// <param name="actor">Who issues them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The units issued.</returns>
    Task<IReadOnlyList<TrackedUnit>> IssueAsync(StockItem item, StockIssue issue, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the units issued, once the observers ran.
    /// </summary>
    /// <param name="units">The units.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(IReadOnlyList<TrackedUnit> units, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the serial numbers of a move between locations.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="transfer">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it would be refused, or nothing.</returns>
    Task<IReadOnlyList<string>> ValidateTransferAsync(StockItem item, StockTransfer transfer, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>
    /// Moves the serial numbers of a move between locations, recording the move on each.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="transfer">The move.</param>
    /// <param name="actor">Who moves them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task TransferAsync(StockItem item, StockTransfer transfer, StockActor actor, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// Hears about units issued, in the issue's unit of work; an observer can set <see cref="TrackedUnit.AssetId"/>.
/// </summary>
public interface IStockIssueObserver
{
    /// <summary>
    /// Units were issued.
    /// </summary>
    /// <param name="context">The issue.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task IssuedAsync(StockIssueContext context, CancellationToken cancellationToken = default);
}

/// <summary>
/// Units issued.
/// </summary>
/// <param name="Issue">The issue.</param>
/// <param name="Item">The stock item.</param>
/// <param name="Units">The tracked units issued.</param>
/// <param name="Actor">Who issued them.</param>
public sealed record StockIssueContext(StockIssue Issue, StockItem Item, IReadOnlyList<TrackedUnit> Units, StockActor Actor);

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

/// <summary>
/// Registers the issue of stock.
/// </summary>
public static class StockIssueServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IStockIssueService"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddStockIssue(this IServiceCollection services)
    {
        services.TryAddScoped<IStockIssueService, StockIssueService>();

        return services;
    }

    /// <summary>
    /// Adds an observer of units issued.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddStockIssueObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IStockIssueObserver
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IStockIssueObserver, TObserver>());

        return services;
    }
}
