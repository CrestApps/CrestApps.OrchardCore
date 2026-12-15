using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using YesSql;

namespace CrestApps.OrchardCore.Bookings.AI;

/// <summary>
/// Sets a bookable product's booking settings (its Booking part) with the rules of the part's editor
/// (<see cref="BookingPartEditorRules"/>): the kind, capacity, options, nights, opening hours and slot length, how far
/// ahead it books, the deposit and when the balance is due, the cancellation fees, request to book and travelers, and the
/// calendar that blocks it. Fields left out keep their value. It needs <c>EditContent</c> on the product, and
/// <c>PublishContent</c> to publish, as the content editor does; the change is published unless a draft is asked
/// for. The generic content tools refuse the Booking part and name this tool.
/// </summary>
internal sealed class SetProductBookingTool : BookingsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductBooking";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "productId": { "type": "string", "description": "The bookable product's content item id." },
        "kind": { "type": "string", "enum": ["departure", "nightly", "timeSlot"], "description": "departure: dated departures such as tours, each with its own capacity (add them with saveBookingDate); nightly: stays by the night, such as rooms; timeSlot: times within opening hours, such as classes or rentals." },
        "capacity": { "type": "integer", "minimum": 0, "description": "Places per date (departures and time slots) or rooms per night (stays)." },
        "pricePerPerson": { "type": "boolean", "description": "Whether the price is per person instead of per booking." },
        "options": {
          "type": "array",
          "description": "Replaces the options, such as a single or a double room: label, how many people it holds and its price change. Keep an option's id to keep carts that hold it. An empty list removes them.",
          "items": {
            "type": "object",
            "properties": {
              "id": { "type": "string" },
              "label": { "type": "string" },
              "people": { "type": "integer", "minimum": 1, "maximum": 50 },
              "priceAdjustment": { "type": "number" }
            },
            "required": ["label"],
            "additionalProperties": false
          }
        },
        "minNights": { "type": "integer", "minimum": 1 },
        "maxNights": { "type": "integer", "minimum": 1 },
        "weekendPrice": { "type": ["number", "null"], "description": "A stay's price for Friday and Saturday nights; null clears it." },
        "openingHours": {
          "type": "array",
          "description": "Replaces the days time slots are offered on: a day, when its first slot starts and when its last one ends (HH:mm). Days left out are closed.",
          "items": {
            "type": "object",
            "properties": {
              "day": { "type": "string", "enum": ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"] },
              "opens": { "type": "string" },
              "closes": { "type": "string" }
            },
            "required": ["day", "opens", "closes"],
            "additionalProperties": false
          }
        },
        "slotMinutes": { "type": "integer", "minimum": 5, "maximum": 1440 },
        "daysAhead": { "type": "integer", "minimum": 1, "maximum": 730, "description": "How many days ahead it can be booked." },
        "depositPercent": { "type": "number", "minimum": 0, "maximum": 99, "description": "The share paid at checkout; 0 to be paid in full." },
        "balanceDueDaysBefore": { "type": "integer", "minimum": 0, "description": "How many days before the date the balance is charged." },
        "cancellationFees": {
          "type": "array",
          "description": "Replaces the cancellation rules: from how many days before the date a fee percent applies. An empty list removes them.",
          "items": {
            "type": "object",
            "properties": {
              "daysBefore": { "type": "integer", "minimum": 0 },
              "feePercent": { "type": "number", "minimum": 0, "maximum": 100 }
            },
            "required": ["daysBefore", "feePercent"],
            "additionalProperties": false
          }
        },
        "requestToBook": { "type": "boolean", "description": "Whether the store confirms a booking before the buyer pays." },
        "askForTravelers": { "type": "boolean", "description": "Whether checkout asks for each traveler's name." },
        "blockingCalendarId": { "type": "string", "description": "A calendar whose busy times can't be booked, such as a room's; an empty text clears it. Needs the Calendars feature." },
        "publish": { "type": "boolean", "description": "Publish the change at once (the default); false saves it in a draft." }
      },
      "required": ["productId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets a bookable product's booking settings with the booking editor's rules: kind (departure, nightly, timeSlot), capacity, price per person, options such as rooms, nights, opening hours and slot length, days ahead, deposit and balance due, cancellation fees, request to book, travelers and the calendar that blocks it. Fields left out keep their value; lists replace the old ones. Published unless publish is false. Use saveBookingDate for the dates themselves.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var productId = ReadString(arguments, "productId");
        var contentManager = services.GetRequiredService<IContentManager>();
        var latest = productId is null ? null : await contentManager.GetAsync(productId, VersionOptions.Latest);
        var type = latest is null ? null : await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(latest.ContentType);

        if (latest is null || type is null || !type.Parts.Any(part => part.PartDefinition?.Name == nameof(BookingPart)))
        {
            return $"Nothing was changed: no bookable product has the id '{productId}'. Use listBookingDates or the catalog tools to find it.";
        }

        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        if (!await authorizationService.AuthorizeAsync(caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        var model = new BookingPartViewModel();

        BookingPartEditorRules.Fill(latest.TryGet<BookingPart>(out var current) ? current : new BookingPart(), model);

        if (Overlay(arguments, model) is { } invalid)
        {
            return "Nothing was changed: " + invalid;
        }

        // The rules run on a new part first, so the stored part is changed only when the fields are valid.
        var localizer = services.GetRequiredService<IStringLocalizer<SetProductBookingTool>>();
        var problems = BookingPartEditorRules.Apply(new BookingPart(), model, localizer);

        if (problems.Count > 0)
        {
            return "Nothing was changed: " + string.Join(" ", problems.Select(problem => problem.Message.Value).Distinct());
        }

        var calendarText = arguments.ContainsKey("blockingCalendarId") ? ReadString(arguments, "blockingCalendarId") ?? string.Empty : null;

        if (!string.IsNullOrEmpty(calendarText))
        {
            var calendars = services.GetService<ICalendarService>();

            if (calendars is null)
            {
                return "Nothing was changed: a blocking calendar needs the Calendars feature.";
            }

            if (await calendars.FindByIdAsync(calendarText, cancellationToken) is null)
            {
                return $"Nothing was changed: there is no calendar with the id '{calendarText}'.";
            }
        }

        var publish = ReadJson(arguments, "publish") is not { ValueKind: JsonValueKind.False };
        var (saved, published, error) = await SaveAsync(services, authorizationService, caller, contentManager, type, latest, publish, part =>
        {
            BookingPartEditorRules.Apply(part, model, localizer);

            if (calendarText is not null)
            {
                part.BlockingCalendarId = calendarText.Length == 0 ? null : calendarText;
            }
        });

        if (error is not null)
        {
            return error;
        }

        saved.TryGet<BookingPart>(out var stored);

        return Json(new
        {
            productId = saved.ContentItemId,
            product = saved.DisplayText,
            published,
            booking = new
            {
                kind = ToCamel(stored.Kind.ToString()),
                capacity = stored.Capacity,
                pricePerPerson = stored.PricePerPerson,
                options = stored.Occupancies.Select(option => new { id = option.Id, label = option.Label, people = option.People, priceAdjustment = option.PriceAdjustment }).ToList(),
                minNights = stored.MinNights,
                maxNights = stored.MaxNights,
                weekendPrice = stored.WeekendPrice,
                openingHours = stored.Hours.Select(hours => new { day = hours.Day.ToString(), opens = hours.Opens, closes = hours.Closes }).ToList(),
                slotMinutes = stored.SlotMinutes,
                daysAhead = stored.DaysAhead,
                depositPercent = stored.DepositPercent,
                balanceDueDaysBefore = stored.BalanceDueDaysBefore,
                cancellationFees = stored.CancellationTiers.Select(tier => new { daysBefore = tier.DaysBefore, feePercent = tier.FeePercent }).ToList(),
                requestToBook = stored.RequestToBook,
                askForTravelers = stored.AskForTravelers,
                blockingCalendarId = stored.BlockingCalendarId,
            },
            note = published ? "The change is published." : "The change is saved in a draft; publish the product to make it live.",
        });
    }

    // Puts the given arguments over the editor's fields, as a person would change them on the form.
    private static string Overlay(AIFunctionArguments arguments, BookingPartViewModel model)
    {
        if (ReadString(arguments, "kind") is { } kind)
        {
            if (!Enum.TryParse<BookingKind>(kind, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return "kind must be departure, nightly or timeSlot.";
            }

            model.Kind = parsed;
        }

        foreach (var (name, apply) in new (string, Action<int>)[]
        {
            ("capacity", value => model.Capacity = value),
            ("minNights", value => model.MinNights = value),
            ("maxNights", value => model.MaxNights = value),
            ("slotMinutes", value => model.SlotMinutes = value),
            ("daysAhead", value => model.DaysAhead = value),
            ("balanceDueDaysBefore", value => model.BalanceDueDaysBefore = value),
        })
        {
            if (!TryReadInt(arguments, name, out var value))
            {
                return $"{name} must be a whole number.";
            }

            if (value is not null)
            {
                apply(value.Value);
            }
        }

        foreach (var (name, apply) in new (string, Action<bool>)[]
        {
            ("pricePerPerson", value => model.PricePerPerson = value),
            ("requestToBook", value => model.RequestToBook = value),
            ("askForTravelers", value => model.AskForTravelers = value),
        })
        {
            if (ReadJson(arguments, name) is { } element)
            {
                if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return $"{name} must be true or false.";
                }

                apply(element.GetBoolean());
            }
        }

        if (arguments.ContainsKey("weekendPrice"))
        {
            model.WeekendPrice = ReadJson(arguments, "weekendPrice") is { } weekend ? NumberText(weekend) : null;
        }

        if (ReadJson(arguments, "depositPercent") is { } deposit)
        {
            model.DepositPercent = NumberText(deposit);
        }

        if (ReadJson(arguments, "options") is { } options)
        {
            if (options.ValueKind != JsonValueKind.Array)
            {
                return "options must be a list.";
            }

            model.Occupancies = [.. options.EnumerateArray().Select(option => new BookingOccupancyViewModel
            {
                Id = Text(option, "id"),
                Label = Text(option, "label"),
                People = option.ValueKind == JsonValueKind.Object && option.TryGetProperty("people", out var people) && people.ValueKind == JsonValueKind.Number && people.TryGetInt32(out var count) ? count : null,
                PriceAdjustment = option.ValueKind == JsonValueKind.Object && option.TryGetProperty("priceAdjustment", out var adjustment) ? NumberText(adjustment) : null,
            })];
        }

        if (ReadJson(arguments, "openingHours") is { } hours)
        {
            if (hours.ValueKind != JsonValueKind.Array)
            {
                return "openingHours must be a list.";
            }

            var open = new Dictionary<DayOfWeek, (string Opens, string Closes)>();

            foreach (var row in hours.EnumerateArray())
            {
                if (!Enum.TryParse<DayOfWeek>(Text(row, "day"), ignoreCase: true, out var day) ||
                    !BookingPartEditorRules.IsTime(Text(row, "opens")) ||
                    !BookingPartEditorRules.IsTime(Text(row, "closes")) ||
                    string.CompareOrdinal(Text(row, "opens"), Text(row, "closes")) >= 0)
                {
                    return "each opening hours row needs a day and when it opens and closes as HH:mm, opening before it closes.";
                }

                open[day] = (Text(row, "opens"), Text(row, "closes"));
            }

            model.Hours = [.. Enum.GetValues<DayOfWeek>().Select(day => open.TryGetValue(day, out var times)
                ? new BookingHoursViewModel { Day = day, Open = true, Opens = times.Opens, Closes = times.Closes }
                : new BookingHoursViewModel { Day = day, Opens = "09:00", Closes = "17:00" })];
        }

        if (ReadJson(arguments, "cancellationFees") is { } fees)
        {
            if (fees.ValueKind != JsonValueKind.Array)
            {
                return "cancellationFees must be a list.";
            }

            model.CancellationTiers = [.. fees.EnumerateArray().Select(fee => new BookingCancellationTierViewModel
            {
                DaysBefore = fee.ValueKind == JsonValueKind.Object && fee.TryGetProperty("daysBefore", out var days) && days.ValueKind == JsonValueKind.Number && days.TryGetInt32(out var count) ? count : null,
                FeePercent = fee.ValueKind == JsonValueKind.Object && fee.TryGetProperty("feePercent", out var percent) ? NumberText(percent) : null,
            })];
        }

        return null;
    }

    private static string Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim()
            : null;

    private static string NumberText(JsonElement element)
        => element.ValueKind switch
        {
            JsonValueKind.Number => element.GetDecimal().ToString(CultureInfo.InvariantCulture),
            JsonValueKind.String => element.GetString(),
            _ => element.ValueKind == JsonValueKind.Null ? null : element.ToString(),
        };

    // Saves the change as the content editor's buttons do: published unless a draft is asked for. Publishing needs
    // PublishContent and is refused while the product has a pending draft, which it would publish too; a product never
    // published keeps the change in its draft; a type that keeps no drafts can only be published. A change the content
    // handlers find not valid is undone.
    private static async Task<(ContentItem Item, bool Published, string Error)> SaveAsync(
        IServiceProvider services,
        IAuthorizationService authorizationService,
        ClaimsPrincipal caller,
        IContentManager contentManager,
        ContentTypeDefinition type,
        ContentItem latest,
        bool publish,
        Action<BookingPart> alter)
    {
        var published = latest.Published ? latest : await contentManager.GetAsync(latest.ContentItemId, VersionOptions.Published);
        var hasPendingDraft = published is not null && published.ContentItemVersionId != latest.ContentItemVersionId;
        var keepsNoDrafts = latest.Published && !type.IsVersionable();

        if (keepsNoDrafts && !publish)
        {
            return (null, false, $"Nothing was changed: the product type '{latest.ContentType}' keeps no drafts, so a change to a published product is published at once. Pass publish: true to make the change.");
        }

        publish = publish && published is not null;

        if (publish && hasPendingDraft)
        {
            return (null, false, "Nothing was changed: the product has unpublished changes, and publishing this change would publish them too. Publish or discard the draft first, or pass publish: false to save the change in the draft.");
        }

        if (publish && !await authorizationService.AuthorizeAsync(caller, CommonPermissions.PublishContent, latest))
        {
            return (null, false, "Nothing was changed: publishing the change needs the permission to publish this product. Pass publish: false to save it in a draft.");
        }

        // The tool calls of one chat message share this session. Write what earlier calls saved first, so a change
        // refused below undoes only itself.
        var session = services.GetService<ISession>();

        if (session is not null)
        {
            await session.SaveChangesAsync();
        }

        // The content manager keeps the items it loaded before the flush; reading them again would hand back an instance
        // the flushed session no longer tracks, and saving it would fail with "An object with the same identity is already
        // part of this transaction". Forget them so the draft below is read from the store.
        services.GetService<IContentManagerSession>()?.Clear();

        var item = await contentManager.GetAsync(latest.ContentItemId, VersionOptions.DraftRequired);

        item.Alter<BookingPart>(alter);

        await contentManager.UpdateAsync(item);

        var validation = await contentManager.ValidateAsync(item);

        if (!validation.Succeeded)
        {
            if (session is not null)
            {
                await session.ResetAsync();
            }

            services.GetService<IContentManagerSession>()?.Clear();

            return (null, false, $"Nothing was saved: the product is not valid. {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage))}");
        }

        if (!publish)
        {
            await contentManager.SaveDraftAsync(item);

            return (item, false, null);
        }

        if (!await contentManager.PublishAsync(item))
        {
            return (null, false, "The change was saved in a draft but not published: a publishing rule of the site stopped it. Publish the product from its editor.");
        }

        return (item, true, null);
    }
}
