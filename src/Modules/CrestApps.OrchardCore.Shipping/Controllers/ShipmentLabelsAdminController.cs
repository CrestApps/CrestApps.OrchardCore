using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Shipping.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking.Distributed;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Shipping.Controllers;

/// <summary>
/// Buys a carrier's label for a shipment being packed: weigh it, compare the carriers' rates, buy one. The shipment is
/// then shipped with the label's carrier and tracking number; one that can't be shipped keeps its label.
/// </summary>
/// <remarks>
/// A shipment gets one label: a purchase holds the shipment's lock from reading the shipment until the label is
/// committed, and a shipment with a label isn't sold another. A label is bought only from rates quoted for the shipment,
/// which <see cref="ShipmentLabelQuotes"/> binds to it.
/// </remarks>
public sealed class ShipmentLabelsAdminController : Controller
{
    private readonly IShipmentStore _shipments;
    private readonly ShipmentLabelRecorder _labelRecorder;
    private readonly IOrderStore _orders;
    private readonly ICarrierProviderResolver _carriers;
    private readonly ShippingOrderRateService _orderRates;
    private readonly ISiteService _siteService;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IDistributedLock _distributedLock;
    private readonly SignedTokenService _tokens;

    internal readonly IHtmlLocalizer H;

    public ShipmentLabelsAdminController(
        IShipmentStore shipments,
        ShipmentLabelRecorder labelRecorder,
        IOrderStore orders,
        ICarrierProviderResolver carriers,
        ShippingOrderRateService orderRates,
        ISiteService siteService,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IDistributedLock distributedLock,
        SignedTokenService tokens,
        IHtmlLocalizer<ShipmentLabelsAdminController> htmlLocalizer)
    {
        _shipments = shipments;
        _labelRecorder = labelRecorder;
        _orders = orders;
        _carriers = carriers;
        _orderRates = orderRates;
        _siteService = siteService;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _distributedLock = distributedLock;
        _tokens = tokens;
        H = htmlLocalizer;
    }

    [Admin("shipping/shipments/{shipmentId}/label", "ShipmentsLabel")]
    public async Task<IActionResult> Label(string shipmentId)
    {
        var (shipment, order, carrier, result) = await LoadAsync(shipmentId);

        if (result is not null)
        {
            return result;
        }

        var settings = await _siteService.GetSettingsAsync<ShippingSettings>();
        var model = new ShipmentLabelViewModel
        {
            Weight = await WeighAsync(shipment, order, settings),
            Length = settings.DefaultParcelLength,
            Width = settings.DefaultParcelWidth,
            Height = settings.DefaultParcelHeight,
        };

        return View(Populate(model, shipment, order, carrier, settings, await GetShipFromAsync(settings)));
    }

    [HttpPost]
    [Admin("shipping/shipments/{shipmentId}/label/rates", "ShipmentsLabelRates")]
    public async Task<IActionResult> Rates(string shipmentId, ShipmentLabelViewModel model)
    {
        var (shipment, order, carrier, result) = await LoadAsync(shipmentId);

        if (result is not null)
        {
            return result;
        }

        var settings = await _siteService.GetSettingsAsync<ShippingSettings>();
        var shipFrom = await GetShipFromAsync(settings);

        Populate(model, shipment, order, carrier, settings, shipFrom);

        if (!model.HasShipFrom || order.ShippingAddress is null)
        {
            return View(nameof(Label), model);
        }

        if (model.Weight <= 0)
        {
            model.Error = H["Enter what the parcel weighs."].Value;

            return View(nameof(Label), model);
        }

        var quote = await carrier.QuoteAsync(ShipmentLabels.BuildRequest(order, shipment, shipFrom, settings, model.Weight, model.Length, model.Width, model.Height), HttpContext.RequestAborted);

        model.Error = quote.Error;
        model.QuoteId = quote.QuoteId;
        model.QuoteToken = quote.Succeeded ? ShipmentLabelQuotes.Protect(_tokens, shipment, carrier, quote, shipFrom, order.ShippingAddress) : null;
        model.Rates = [.. quote.Rates.OrderBy(rate => rate.Amount)];

        return View(nameof(Label), model);
    }

    [HttpPost]
    [Admin("shipping/shipments/{shipmentId}/label/buy", "ShipmentsLabelBuy")]
    public async Task<IActionResult> Buy(string shipmentId, ShipmentLabelViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ShippingPermissions.FulfillOrders))
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(shipmentId))
        {
            return NotFound();
        }

        // A double click, or a second member of staff, waits here and then finds the label the first one bought.
        var (locker, locked) = await ShipmentLabels.TryLockAsync(_distributedLock, shipmentId);

        if (!locked)
        {
            await _notifier.WarningAsync(H["A label is being bought for this shipment right now. Check the shipment before buying another."]);

            return RedirectToAction(nameof(Label), new { shipmentId });
        }

        await using (locker)
        {
            return await BuyLockedAsync(shipmentId, model);
        }
    }

    // Reads the shipment inside its lock, so a label the previous holder bought is seen, and commits before the lock is
    // let go.
    private async Task<IActionResult> BuyLockedAsync(string shipmentId, ShipmentLabelViewModel model)
    {
        var (shipment, order, carrier, result) = await LoadAsync(shipmentId);

        if (result is not null)
        {
            return result;
        }

        var shipFrom = await GetShipFromAsync(await _siteService.GetSettingsAsync<ShippingSettings>());

        if (!ShipmentLabelQuotes.IsFor(_tokens, model?.QuoteToken, shipment, carrier, model?.QuoteId, model?.RateId, shipFrom, order.ShippingAddress))
        {
            await _notifier.ErrorAsync(H["These rates weren't quoted for this shipment as it is now, or are over an hour old. Compare the rates again."]);

            return RedirectToAction(nameof(Label), new { shipmentId });
        }

        // From the purchase to the commit, nothing stops for an aborted request: a label the carrier sold is paid for, and
        // a shipment that didn't record it would be sold a second one.
        var label = await carrier.BuyLabelAsync(model.QuoteId, model.RateId, CancellationToken.None);

        if (label.IsUnconfirmed)
        {
            await _notifier.WarningAsync(H["{0} The label may have been bought: check the carrier account before you buy another for this shipment.", label.Error]);

            return RedirectToAction(nameof(Label), new { shipmentId });
        }

        if (!label.Succeeded)
        {
            await _notifier.ErrorAsync(H["The label couldn't be bought: {0}", label.Error]);

            return RedirectToAction(nameof(Label), new { shipmentId });
        }

        // Without a web address the shipment has no print button.
        var hasLink = ShipmentLabels.GetWebLink(label.LabelUrl) is not null;

        switch (await _labelRecorder.RecordAsync(shipment, label))
        {
            case ShipmentLabelOutcome.Shipped:
                await _notifier.SuccessAsync(hasLink
                    ? H["Label bought: {0}, tracking number {1}. Print it from the shipment.", label.Carrier, label.TrackingNumber]
                    : H["Label bought: {0}, tracking number {1}. Print it in the carrier account.", label.Carrier, label.TrackingNumber]);
                break;
            case ShipmentLabelOutcome.NotShipped:
                await _notifier.WarningAsync(hasLink
                    ? H["Label bought: {0}, tracking number {1}, but the shipment couldn't be marked shipped. Print the label from the shipment, then choose 'Mark shipped'. Don't buy another label.", label.Carrier, label.TrackingNumber]
                    : H["Label bought: {0}, tracking number {1}, but the shipment couldn't be marked shipped. Print the label in the carrier account, then choose 'Mark shipped'. Don't buy another label.", label.Carrier, label.TrackingNumber]);
                break;
            case ShipmentLabelOutcome.AlreadyLeft:
                await _notifier.WarningAsync(hasLink
                    ? H["Label bought: {0}, tracking number {1}, but the shipment had left meanwhile. It keeps the tracking it left with, and the label can be printed from it. If you don't need the label, ask the carrier account for a refund.", label.Carrier, label.TrackingNumber]
                    : H["Label bought: {0}, tracking number {1}, but the shipment had left meanwhile. It keeps the tracking it left with, and the label can be printed in the carrier account. If you don't need the label, ask there for a refund.", label.Carrier, label.TrackingNumber]);
                break;
            default:
                await _notifier.ErrorAsync(H["The label was bought, but it couldn't be saved on the shipment. Its tracking number is {0}: enter it on the shipment, or on a new one if it was removed, and don't buy another label.", label.TrackingNumber]);
                break;
        }

        return RedirectToRoute("OrdersDetail", new { orderId = order.ItemId });
    }

    private async Task<(Shipment Shipment, Orders.Core.Models.Order Order, ICarrierProvider Carrier, IActionResult Result)> LoadAsync(string shipmentId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ShippingPermissions.FulfillOrders))
        {
            return (null, null, null, Forbid());
        }

        var shipment = string.IsNullOrEmpty(shipmentId) ? null : await _shipments.FindByIdAsync(shipmentId, HttpContext.RequestAborted);
        var order = shipment is null ? null : await _orders.FindByIdAsync(shipment.OrderId, HttpContext.RequestAborted);

        if (shipment is null || order is null)
        {
            return (null, null, null, NotFound());
        }

        if (shipment.Status != ShipmentStatus.Pending)
        {
            await _notifier.WarningAsync(H["This shipment has already left."]);

            return (null, null, null, RedirectToRoute("OrdersDetail", new { orderId = order.ItemId }));
        }

        if (shipment.HasLabel)
        {
            await _notifier.WarningAsync(string.IsNullOrEmpty(shipment.LabelUrl)
                ? H["This shipment already has its label. Print it in the carrier account."]
                : H["This shipment already has its label. Print it from the shipment."]);

            return (null, null, null, RedirectToRoute("OrdersDetail", new { orderId = order.ItemId }));
        }

        var carrier = await _carriers.GetDefaultAsync();

        if (carrier is null)
        {
            await _notifier.WarningAsync(H["Choose a default carrier provider, such as EasyPost, in 'Settings' › 'Commerce' › 'Shipping' to buy labels."]);

            return (null, null, null, RedirectToRoute("OrdersDetail", new { orderId = order.ItemId }));
        }

        return (shipment, order, carrier, null);
    }

    // The shipping settings' ship-from address, or the store's address when it's empty.
    private Task<Addresses.Models.Address> GetShipFromAsync(ShippingSettings settings)
        => ShipmentLabels.GetShipFromAsync(_siteService, settings);

    private static ShipmentLabelViewModel Populate(ShipmentLabelViewModel model, Shipment shipment, Orders.Core.Models.Order order, ICarrierProvider carrier, ShippingSettings settings, Addresses.Models.Address shipFrom)
    {
        model.Shipment = shipment;
        model.Order = order;
        model.WeightUnit = settings.WeightUnit;
        model.HasShipFrom = shipFrom is not null;
        model.CarrierName = carrier.DisplayName;

        return model;
    }

    // The shipment's items, weighed as the checkout weighed them, plus the box.
    private Task<decimal> WeighAsync(Shipment shipment, Orders.Core.Models.Order order, ShippingSettings settings)
        => ShipmentLabels.WeighAsync(_orderRates, shipment, order, settings, HttpContext.RequestAborted);
}
