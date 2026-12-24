using System.Text.Json.Nodes;
using System.Text.Json.Settings;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Bookings.Drivers;

/// <summary>
/// Each traveler's details on the Contact step, once per person of each booking whose product asks for them, from the
/// Traveler content type's fields, and, for a signed-in buyer, who the traveler is among the people they speak for. What
/// the buyer enters is kept on the booking as soon as the step is valid.
/// </summary>
internal sealed class BookingTravelersCheckoutFlowDisplayDriver : CheckoutFlowDisplayDriver
{
    // Enough for a group, not for a form that never ends.
    private const int MaxTravelers = 20;

    private readonly IBookingStore _bookings;
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IContentItemDisplayManager _contentItemDisplayManager;
    private readonly BookingAttendeeChoices _attendeeChoices;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public BookingTravelersCheckoutFlowDisplayDriver(
        IBookingStore bookings,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IContentItemDisplayManager contentItemDisplayManager,
        BookingAttendeeChoices attendeeChoices,
        IHttpContextAccessor httpContextAccessor)
    {
        _bookings = bookings;
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _contentItemDisplayManager = contentItemDisplayManager;
        _attendeeChoices = attendeeChoices;
        _httpContextAccessor = httpContextAccessor;
    }

    protected override string StepKey
        => CustomersConstants.ContactStepKey;

    protected override async Task<IDisplayResult> EditStepAsync(CheckoutFlow flow, BuildEditorContext context)
        => await BuildAsync(flow, context.Updater, update: false);

    protected override async Task<IDisplayResult> UpdateStepAsync(CheckoutFlow flow, UpdateEditorContext context)
        => await BuildAsync(flow, context.Updater, update: true);

    private async Task<IDisplayResult> BuildAsync(CheckoutFlow flow, IUpdateModel updater, bool update)
    {
        if (flow.Session is not CheckoutSession session ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            !await HasFieldsAsync())
        {
            return null;
        }

        var bookings = new List<(Booking Booking, int People)>();

        foreach (var booking in await _bookings.ListByOrderAsync(session.ReferenceId))
        {
            if (booking.Status is BookingStatus.Held or BookingStatus.Requested &&
                (await _contentManager.GetAsync(booking.ContentItemId, VersionOptions.Published))?.TryGet<BookingPart>(out var part) == true &&
                part.AskForTravelers)
            {
                bookings.Add((booking, Math.Min(MaxTravelers, Math.Max(1, booking.People))));
            }
        }

        if (bookings.Count == 0)
        {
            return null;
        }

        var sections = new List<(string Title, IList<IShape> Editors)>();
        var attendeeFields = new List<IList<(string Name, string Selected)>>();

        // A signed-in buyer says who each traveler is among the people they speak for, such as their children.
        var httpContext = _httpContextAccessor.HttpContext;
        var userId = httpContext?.User?.Identity?.IsAuthenticated == true ? httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value : null;
        var choices = await _attendeeChoices.ListAsync(userId, httpContext?.RequestAborted ?? default);
        var form = update && choices.Count > 0 && httpContext?.Request.HasFormContentType == true ? await httpContext.Request.ReadFormAsync() : null;

        foreach (var (booking, people) in bookings)
        {
            var editors = new List<IShape>();
            var travelers = new List<JsonObject>();
            var fields = new List<(string Name, string Selected)>();
            var attendees = new List<BookingAttendee>();

            for (var i = 0; i < people; i++)
            {
                var item = await _contentManager.NewAsync(BookingsConstants.TravelerContentType);

                if (booking.Travelers is { } kept && i < kept.Count && kept[i] is not null)
                {
                    item.Merge(kept[i].DeepClone(), new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
                }

                var prefix = $"Traveler.{booking.ItemId}.{i}";
                var editor = update
                    ? await _contentItemDisplayManager.UpdateEditorAsync(item, updater, isNew: true, htmlFieldPrefix: prefix)
                    : await _contentItemDisplayManager.BuildEditorAsync(item, updater, isNew: true, htmlFieldPrefix: prefix);

                editors.Add(editor);
                travelers.Add(GetContent(item));

                if (choices.Count > 0)
                {
                    var name = $"Attendee.{booking.ItemId}.{i}";
                    var selected = form is not null
                        ? form[name].ToString()
                        : booking.Attendees?.FirstOrDefault(attendee => attendee.Person == i)?.Party.ToString();

                    // Only one of the buyer's own people can be chosen.
                    if (!choices.Any(choice => string.Equals(choice.Party.ToString(), selected, StringComparison.Ordinal)))
                    {
                        selected = null;
                    }

                    fields.Add((name, selected));

                    if (PartyRef.TryParse(selected, out var party))
                    {
                        attendees.Add(new BookingAttendee { Person = i, Party = party });
                    }
                }
            }

            // A field left wrong keeps the buyer on the step, with what they typed, until it is put right.
            if (update && updater.ModelState.IsValid)
            {
                booking.Travelers = travelers;

                // People the store linked to someone the buyer can't choose stay linked.
                if (choices.Count > 0)
                {
                    booking.Attendees = [.. (booking.Attendees ?? [])
                        .Where(attendee => attendee.Person >= people || !choices.Any(choice => choice.Party == attendee.Party) && !attendees.Any(chosen => chosen.Person == attendee.Person))
                        .Concat(attendees)
                        .OrderBy(attendee => attendee.Person)];
                }

                await _bookings.UpdateAsync(booking);
            }

            sections.Add((booking.Title, editors));
            attendeeFields.Add(fields);
        }

        return Initialize<BookingTravelersViewModel>("CheckoutBookingTravelers", model =>
        {
            model.Bookings = sections;
            model.AttendeeFields = attendeeFields;
            model.AttendeeChoices = [.. choices.Select(choice => (choice.Party.ToString(), choice.Name))];
        }).Location("Content:6");
    }

    private async Task<bool> HasFieldsAsync()
    {
        var type = await _contentDefinitionManager.GetTypeDefinitionAsync(BookingsConstants.TravelerContentType);

        return type is not null && type.Parts.Any(part =>
            part.PartDefinition.Fields.Any() ||
            !string.Equals(part.PartDefinition.Name, BookingsConstants.TravelerContentType, StringComparison.Ordinal));
    }

    private static JsonObject GetContent(ContentItem item)
    {
        var content = new JsonObject();

        foreach (var (name, value) in (JsonObject)item.Content)
        {
            if (value is JsonObject)
            {
                content[name] = value.DeepClone();
            }
        }

        return content;
    }
}
