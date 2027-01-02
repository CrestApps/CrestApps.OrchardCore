using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.ContentManagement;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// Reads the posted requisition form into a requisition, and fills the form with a requisition and its choices.
/// </summary>
public sealed class PurchaseRequisitionEditor
{
    private const string TicketKind = "Ticket";

    private readonly PurchaseRequisitionManager _requisitions;
    private readonly IStockItemStore _items;
    private readonly IInventoryLocationService _locations;
    private readonly IProductCurrencyProvider _currencyProvider;
    private readonly ISiteService _siteService;
    private readonly IContentManager _contentManager;
    private readonly ISession _session;
    private readonly ISupplierDirectory _suppliers;
    private readonly IRecordDirectory _recordDirectory;
    private readonly ISupplierPriceService _prices;

    public PurchaseRequisitionEditor(
        PurchaseRequisitionManager requisitions,
        IStockItemStore items,
        IInventoryLocationService locations,
        IProductCurrencyProvider currencyProvider,
        ISiteService siteService,
        IContentManager contentManager,
        ISession session,
        ISupplierDirectory suppliers = null,
        IRecordDirectory recordDirectory = null,
        ISupplierPriceService prices = null)
    {
        _requisitions = requisitions;
        _items = items;
        _locations = locations;
        _currencyProvider = currencyProvider;
        _siteService = siteService;
        _contentManager = contentManager;
        _session = session;
        _suppliers = suppliers;
        _recordDirectory = recordDirectory;
        _prices = prices;
    }

    /// <summary>
    /// Reads the form into the requisition.
    /// </summary>
    /// <param name="requisition">The requisition.</param>
    /// <param name="model">The form.</param>
    /// <param name="canManage">Whether the person may choose who each line is bought from.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task ApplyAsync(PurchaseRequisition requisition, PurchaseRequisitionEditViewModel model, bool canManage, CancellationToken cancellationToken = default)
    {
        model ??= new PurchaseRequisitionEditViewModel();

        requisition.Title = model.Title;
        requisition.Note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim();
        requisition.NeededBy = model.NeededBy is { } neededBy ? DateOnly.FromDateTime(neededBy) : null;
        requisition.Currency = string.IsNullOrWhiteSpace(model.Currency) ? requisition.Currency : model.Currency.Trim().ToUpperInvariant();

        // Where the stock arrives can change until some of it is ordered.
        if (!requisition.Lines.Any(line => line.PurchaseOrderId is not null) && (await _locations.GetLocationsAsync()).Any(location => location.LocationId == model.LocationId))
        {
            requisition.LocationId = model.LocationId;
        }

        if (!string.IsNullOrWhiteSpace(model.AccountId))
        {
            requisition.AccountId = model.AccountId.Trim();
        }
        else if (string.IsNullOrEmpty(model.AccountId) && requisition.IsDraft)
        {
            requisition.AccountId = null;
        }

        // A ticket can be named as the demand of a requisition that has no other.
        if (requisition.Demand.IsEmpty || requisition.Demand.Kind == TicketKind)
        {
            requisition.Demand = RecordRef.TryParse(model.DemandTicket, out var ticket) && ticket.Kind == TicketKind ? ticket : default;
        }

        foreach (var posted in model.Lines ?? [])
        {
            if (posted is null || requisition.Lines.FirstOrDefault(line => line.LineId == posted.LineId) is not { } line)
            {
                continue;
            }

            var ordered = line.PurchaseOrderId is not null || line.FromStock > 0 || line.Delivered > 0;

            if (posted.Remove && !ordered)
            {
                requisition.Lines.Remove(line);

                continue;
            }

            if (!ordered && posted.Quantity is { } quantity)
            {
                line.Quantity = quantity;
            }

            if (!ordered && posted.UnitCost is { } cost)
            {
                line.UnitCost = cost;
            }

            if (canManage && line.PurchaseOrderId is null)
            {
                await ApplySupplierAsync(line, posted.SupplierAccountId, posted.Supplier, cancellationToken);
            }
        }

        foreach (var stockItemId in (model.AddStockItemIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal))
        {
            if (requisition.Lines.Any(line => line.StockItemId == stockItemId && line.PurchaseOrderId is null) ||
                await _items.FindByIdAsync(stockItemId, cancellationToken) is not { Archived: false } item)
            {
                continue;
            }

            var line = new PurchaseRequisitionLine { LineId = UniqueId.GenerateId(), StockItemId = item.ItemId, Title = item.Title, Sku = item.Sku, Quantity = 1 };

            await ApplySupplierAsync(line, item.PreferredSupplierAccountId, null, cancellationToken);

            // The line starts at its supplier's price; without a usual supplier, the one with the lowest valid price.
            if (_prices is not null)
            {
                await _prices.PriceRequisitionLineAsync(requisition, line, item, cancellationToken);
            }

            requisition.Lines.Add(line);
        }
    }

    /// <summary>
    /// Adds what is wrong with the requisition to the form's errors.
    /// </summary>
    /// <param name="requisition">The requisition.</param>
    /// <param name="modelState">Where the errors go.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task ValidateAsync(PurchaseRequisition requisition, ModelStateDictionary modelState, CancellationToken cancellationToken = default)
    {
        var result = await _requisitions.ValidateAsync(requisition, cancellationToken);

        foreach (var error in result.Errors)
        {
            modelState.AddModelError(error.MemberNames.FirstOrDefault() ?? string.Empty, error.ErrorMessage);
        }
    }

    /// <summary>
    /// Saves the form of a requisition before something else is done with it.
    /// </summary>
    /// <param name="requisition">The requisition.</param>
    /// <param name="model">The form.</param>
    /// <param name="canManage">Whether the person may choose who each line is bought from.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is wrong with the form, or nothing once it's saved.</returns>
    public async Task<IReadOnlyList<string>> SaveAsync(PurchaseRequisition requisition, PurchaseRequisitionEditViewModel model, bool canManage, CancellationToken cancellationToken = default)
    {
        await ApplyAsync(requisition, model, canManage, cancellationToken);

        var validation = await _requisitions.ValidateAsync(requisition, cancellationToken);

        if (!validation.Succeeded)
        {
            await _session.CancelAsync();

            return [.. validation.Errors.Select(error => error.ErrorMessage)];
        }

        await _requisitions.UpdateAsync(requisition, cancellationToken: cancellationToken);

        return [];
    }

    /// <summary>
    /// Commits the request's changes. Requisitions and purchase orders are concurrency-checked: a change racing another
    /// one is refused here.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether they were saved.</returns>
    public async Task<bool> TryCommitAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _session.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (ConcurrencyException)
        {
            await _session.CancelAsync();

            return false;
        }
    }

    /// <summary>
    /// Fills the form with the requisition and the choices of its fields.
    /// </summary>
    /// <param name="model">The form.</param>
    /// <param name="requisition">The requisition, or <see langword="null"/> for a new one.</param>
    /// <param name="keepPosted">Whether to keep what was posted instead of what the requisition has.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task PopulateAsync(PurchaseRequisitionEditViewModel model, PurchaseRequisition requisition, bool keepPosted = false, CancellationToken cancellationToken = default)
    {
        var locations = await _locations.GetLocationsAsync();
        var currencies = await _currencyProvider.GetCurrenciesAsync(cancellationToken);

        if (requisition is not null && !keepPosted)
        {
            model.RequisitionId = requisition.ItemId;
            model.Title = requisition.Title;
            model.AccountId = requisition.AccountId;
            model.Currency = requisition.Currency;
            model.LocationId = requisition.LocationId;
            model.NeededBy = requisition.NeededBy?.ToDateTime(TimeOnly.MinValue);
            model.Note = requisition.Note;
            model.DemandTicket = requisition.Demand.Kind == TicketKind ? requisition.Demand.ToString() : null;
        }

        model.Requisition = requisition;
        model.RequisitionId ??= requisition?.ItemId;
        model.LocationId ??= locations[0].LocationId;
        model.Currency ??= await PurchaseCurrencyDefaults.GetAsync(_siteService, currencies);
        model.Locations = [.. locations.Where(location => location.OwnerKind is null).Select(location => new SelectListItem(location.Name, location.LocationId, location.LocationId == model.LocationId))];
        model.Currencies = currencies.ToSelectList(model.Currency) ?? [];
        model.Suppliers = await _suppliers.GetSelectListAsync(cancellationToken: cancellationToken);
        model.CanPickTicket = _recordDirectory?.GetSource(TicketKind) is not null;

        if (!string.IsNullOrEmpty(model.AccountId) &&
            await _contentManager.GetAsync(model.AccountId, VersionOptions.Latest) is { } account)
        {
            model.AccountJson = JsonSerializer.Serialize(new[] { new { value = account.ContentItemId, text = account.DisplayText } });
        }
    }

    private async Task ApplySupplierAsync(PurchaseRequisitionLine line, string supplierAccountId, string supplier, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(supplierAccountId) && _suppliers is not null && await _suppliers.FindAsync(supplierAccountId, cancellationToken) is { } account)
        {
            line.SupplierAccountId = account.AccountId;
            line.Supplier = account.Name;
        }
        else if (!string.IsNullOrWhiteSpace(supplier))
        {
            line.SupplierAccountId = null;
            line.Supplier = supplier.Trim();
        }
        else if (supplierAccountId is not null && supplier is not null)
        {
            line.SupplierAccountId = null;
            line.Supplier = null;
        }
    }
}
