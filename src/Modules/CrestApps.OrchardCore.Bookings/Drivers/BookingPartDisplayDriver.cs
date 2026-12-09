using System.Globalization;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Bookings.Drivers;

/// <summary>
/// The Booking part: its editor, and the date picker on its product's page, whose fields post with Add to cart.
/// </summary>
internal sealed class BookingPartDisplayDriver : ContentPartDisplayDriver<BookingPart>
{
    private const string ProductActionDisplayType = "ProductAction";
    private const int OccupancyRows = 4;
    private const int TierRows = 4;

    private readonly BookingCapacityService _capacity;
    private readonly IBookingSlotStore _slots;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;
    private readonly IShopperCurrency _shopperCurrency;

    internal readonly IStringLocalizer S;

    public BookingPartDisplayDriver(
        BookingCapacityService capacity,
        IBookingSlotStore slots,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<BookingPartDisplayDriver> stringLocalizer,
        IShopperCurrency shopperCurrency)
    {
        _capacity = capacity;
        _slots = slots;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
        _shopperCurrency = shopperCurrency;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(BookingPart part, BuildPartDisplayContext context)
    {
        if (context.DisplayType != ProductActionDisplayType ||
            _httpContextAccessor.HttpContext?.Request.RouteValues["contentItemId"] is not string shown ||
            shown != part.ContentItem.ContentItemId)
        {
            return null;
        }

        return Initialize<BookingPickerViewModel>("BookingPicker", model => BuildPickerAsync(part, model))
            .Location(ProductActionDisplayType, "Actions:4");
    }

    public override IDisplayResult Edit(BookingPart part, BuildPartEditorContext context)
        => Initialize<BookingPartViewModel>(GetEditorShapeType(context), model =>
        {
            BookingPartEditorRules.Fill(part, model);

            while (model.Occupancies.Count < OccupancyRows)
            {
                model.Occupancies.Add(new BookingOccupancyViewModel());
            }

            while (model.CancellationTiers.Count < TierRows)
            {
                model.CancellationTiers.Add(new BookingCancellationTierViewModel());
            }

            model.ContentItemId = context.IsNew ? null : part.ContentItem.ContentItemId;
            model.Currency = part.ContentItem.TryGet<ProductPart>(out var product) ? product.Currency : null;
        });

    public override async Task<IDisplayResult> UpdateAsync(BookingPart part, UpdatePartEditorContext context)
    {
        var model = new BookingPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        foreach (var (field, message) in BookingPartEditorRules.Apply(part, model, S))
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return Edit(part, context);
    }

    private async ValueTask BuildPickerAsync(BookingPart part, BookingPickerViewModel model)
    {
        var item = part.ContentItem;
        var timeZone = await _capacity.GetTimeZoneAsync();
        var localNow = await _capacity.GetLocalNowAsync();
        var today = DateOnly.FromDateTime(localNow);
        var currency = item.TryGet<ProductPart>(out var product) ? product.Currency : null;
        var query = _httpContextAccessor.HttpContext?.Request.Query;

        model.FormId = "add-to-cart-" + item.ContentItemId;
        model.Title = item.DisplayText;
        model.Kind = part.Kind;
        model.Occupancies = [.. BookingCartLineHandler.GetOccupancies(part)];
        model.MinNights = Math.Max(1, part.MinNights);
        model.MaxNights = Math.Max(part.MinNights, part.MaxNights);
        model.MinDate = BookingSchedule.ToKey(today);
        model.MaxDate = BookingSchedule.ToKey(today.AddDays(Math.Max(1, part.DaysAhead)));
        model.SelectedDate = query?["date"].ToString();
        model.SelectedEnd = query?["end"].ToString();
        model.PricePerPerson = part.PricePerPerson;
        model.RequestToBook = part.RequestToBook;
        model.DepositPercent = part.DepositPercent;
        model.BalanceDueDaysBefore = part.BalanceDueDaysBefore;
        model.CancellationTiers = [.. part.CancellationTiers ?? []];

        var culture = CultureInfo.CurrentCulture;

        if (part.Kind == BookingKind.Departure)
        {
            var slots = await _slots.ListAsync(item.ContentItemId, _clock.UtcNow, _clock.UtcNow.AddDays(800));
            var departures = new List<BookingPickerOption>();

            foreach (var slot in slots.Where(slot => !slot.Closed && DateOnly.FromDateTime(BookingEmailSender.ToLocal(slot.StartsUtc, timeZone)) >= today))
            {
                // A date's own price is shown in the shopper's currency, as the product's is.
                var price = slot.Price is { } own
                    ? await _shopperCurrency.FormatForShopperAsync(own, currency)
                    : null;

                departures.Add(new BookingPickerOption(slot.SlotKey, BookingSchedule.GetLocalStart(slot.SlotKey)?.ToString("D", culture) ?? slot.SlotKey, slot.Remaining, price));
            }

            model.Departures = departures;
        }
        else if (part.Kind == BookingKind.TimeSlot)
        {
            // The next two weeks' times, less those taken.
            var keys = new List<string>();

            for (var day = today; day < today.AddDays(Math.Min(14, Math.Max(1, part.DaysAhead))); day = day.AddDays(1))
            {
                keys.AddRange(BookingSchedule.GetTimes(part, day).Where(time => time > localNow).Select(BookingSchedule.ToKey));
            }

            var taken = (await _slots.ListAsync(item.ContentItemId, keys)).ToDictionary(slot => slot.SlotKey, StringComparer.Ordinal);

            model.Days = [.. keys
                .Select(key => (Key: key, Start: BookingSchedule.GetLocalStart(key).Value, Remaining: taken.TryGetValue(key, out var slot) ? (slot.Closed ? 0 : slot.Remaining) : part.Capacity))
                .Where(entry => entry.Remaining > 0)
                .GroupBy(entry => DateOnly.FromDateTime(entry.Start))
                .Select(group => (group.Key.ToDateTime(TimeOnly.MinValue).ToString("D", culture), (IList<BookingPickerOption>)[.. group.Select(entry => new BookingPickerOption(entry.Key, entry.Start.ToString("t", culture), entry.Remaining, null))]))];
        }
    }
}
