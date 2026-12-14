using System.Globalization;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using CrestApps.OrchardCore.Core.Services;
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
    private readonly BookingPricing _pricing;
    private readonly IBookingSlotStore _slots;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;
    private readonly IShopperCurrency _shopperCurrency;
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    public BookingPartDisplayDriver(
        BookingCapacityService capacity,
        BookingPricing pricing,
        IBookingSlotStore slots,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<BookingPartDisplayDriver> stringLocalizer,
        IShopperCurrency shopperCurrency,
        IServiceProvider serviceProvider)
    {
        _capacity = capacity;
        _pricing = pricing;
        _slots = slots;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
        _shopperCurrency = shopperCurrency;
        _serviceProvider = serviceProvider;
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
        item.TryGet<ProductPart>(out var product);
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
        model.MaxOccurrences = part.Kind == BookingKind.TimeSlot && part.MaxOccurrences >= 2 ? part.MaxOccurrences : 0;
        model.ContentItemId = item.ContentItemId;

        var culture = CultureInfo.CurrentCulture;

        if (part.Kind == BookingKind.Departure)
        {
            var slots = await _slots.ListAsync(item.ContentItemId, _clock.UtcNow, _clock.UtcNow.AddDays(800));
            var departures = new List<BookingPickerOption>();

            // A date another feature closes, such as one busy on the calendar the product is blocked with, isn't offered.
            var closed = await _capacity.GetClosedSlotKeysAsync(item.ContentItemId, part, [.. slots.Select(slot => slot.SlotKey)]);

            var open = slots.Where(slot => !slot.Closed && !closed.Contains(slot.SlotKey) && DateOnly.FromDateTime(BookingEmailSender.ToLocal(slot.StartsUtc, timeZone)) >= today).ToList();
            var prices = await GetPriceLabelsAsync(part, product, [.. open.Select(slot => slot.SlotKey)], open);

            // The page opened from a waitlist offer's link shows the places kept for the person on its date.
            var offer = await FindOfferAsync(item.ContentItemId, query?["offer"].ToString());

            if (offer is not null)
            {
                model.OfferToken = query["offer"].ToString();
                model.OfferDate = offer.SlotKey;
                model.OfferPeople = offer.People;
                model.OfferExpires = (await _serviceProvider.GetRequiredService<ILocalClock>().ConvertToLocalAsync(offer.OfferExpiresUtc.Value)).DateTime;
                model.SelectedDate = offer.SlotKey;
            }

            foreach (var slot in open)
            {
                var kept = offer is not null && slot.SlotKey == offer.SlotKey ? Math.Min(offer.People, slot.Offered) : 0;

                departures.Add(new BookingPickerOption(slot.SlotKey, BookingSchedule.GetLocalStart(slot.SlotKey)?.ToString("D", culture) ?? slot.SlotKey, slot.Remaining + kept, prices.GetValueOrDefault(slot.SlotKey)));
            }

            model.Departures = departures;

            // A full date can be waited for, when the product keeps a waitlist.
            if (part.Waitlist)
            {
                model.WaitlistDates = [.. departures.Where(departure => departure.Remaining <= 0)];

                if (model.WaitlistDates.Count > 0 && _httpContextAccessor.HttpContext?.User is { Identity.IsAuthenticated: true } user)
                {
                    var choices = await _serviceProvider.GetRequiredService<BookingAttendeeChoices>().ListAsync(user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value);

                    model.AttendeeChoices = [.. choices.Select(choice => (choice.Party.ToString(), choice.Name))];
                }
            }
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

            // A time another feature closes, such as one busy on the blocking calendar or one the reserved resource is full
            // at, isn't offered.
            var closed = await _capacity.GetClosedSlotKeysAsync(item.ContentItemId, part, keys);

            var free = keys
                .Select(key => (Key: key, Start: BookingSchedule.GetLocalStart(key).Value, Remaining: closed.Contains(key) ? 0 : taken.TryGetValue(key, out var slot) ? (slot.Closed ? 0 : slot.Remaining) : part.Capacity))
                .Where(entry => entry.Remaining > 0)
                .ToList();
            var prices = await GetPriceLabelsAsync(part, product, [.. free.Select(entry => entry.Key)], [.. taken.Values]);

            model.Days = [.. free
                .GroupBy(entry => DateOnly.FromDateTime(entry.Start))
                .Select(group => (group.Key.ToDateTime(TimeOnly.MinValue).ToString("D", culture), (IList<BookingPickerOption>)[.. group.Select(entry => new BookingPickerOption(entry.Key, entry.Start.ToString("t", culture), entry.Remaining, prices.GetValueOrDefault(entry.Key)))]))];
        }
    }

    // The open waitlist offer a signed token names, for this product.
    private async Task<BookingWaitlistEntry> FindOfferAsync(string contentItemId, string token)
    {
        if (string.IsNullOrWhiteSpace(token) ||
            _serviceProvider.GetService<SignedTokenService>()?.Unprotect(BookingsConstants.WaitlistOfferPurpose, token) is not { Length: > 0 } entryId ||
            await _serviceProvider.GetRequiredService<IBookingWaitlistStore>().FindByIdAsync(entryId) is not { Status: BookingWaitlistStatus.Offered } entry ||
            !string.Equals(entry.ContentItemId, contentItemId, StringComparison.Ordinal) ||
            entry.OfferExpiresUtc is not { } expires ||
            expires <= _clock.UtcNow)
        {
            return null;
        }

        return entry;
    }

    // The price of each date or time that doesn't cost the product's own price, its own or as the price providers leave it
    // for the shopper, in the shopper's currency, as the product's price is shown.
    private async Task<Dictionary<string, string>> GetPriceLabelsAsync(BookingPart part, ProductPart product, IReadOnlyList<string> keys, IReadOnlyList<BookingSlot> slots)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);

        if (keys.Count == 0)
        {
            return labels;
        }

        var item = part.ContentItem;
        var basePrice = ProductSale.GetPrice(product, null, _clock.UtcNow) ?? 0m;
        var occupancies = BookingCartLineHandler.GetOccupancies(part);
        var occupancy = occupancies.Count == 1 ? occupancies[0] : null;
        var cancellationToken = _httpContextAccessor.HttpContext?.RequestAborted ?? default;

        var byKey = slots.Where(slot => slot?.SlotKey is not null).GroupBy(slot => slot.SlotKey, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var key in keys)
        {
            // Each date or time is priced on its own, as a booking of one date is.
            var slot = byKey.GetValueOrDefault(key);
            var prices = await _pricing.GetPricesAsync(new BookingPriceRequest
            {
                ContentItem = item,
                Part = part,
                SlotKeys = [key],
                Slots = slot is null ? [] : [slot],
                Occupancy = occupancy,
                People = Math.Max(1, occupancy?.People ?? 1),
                Currency = product?.Currency,
                ProductPrice = basePrice,
            }, cancellationToken);

            if (prices[0] != basePrice || slot?.Price is not null)
            {
                labels[key] = await _shopperCurrency.FormatForShopperAsync(prices[0], product?.Currency, cancellationToken: cancellationToken);
            }
        }

        return labels;
    }
}
