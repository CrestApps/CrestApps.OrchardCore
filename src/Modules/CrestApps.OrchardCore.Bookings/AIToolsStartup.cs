using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Bookings.AI;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Bookings;

/// <summary>
/// Registers the bookings AI tools when the Orchard Core AI Agent feature is on: listing and reading bookings, finishing, canceling (with a
/// refund) and charging the balance, the dates and the booking settings of bookable products, and, for shoppers, finding
/// what has room and adding a booking to their own cart. The two money tools ask for approval and need an amount, its
/// currency and an idempotency key. The generic content tools refuse the Booking part and name <c>setProductBooking</c>.
/// </summary>
[Feature(BookingsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListBookingsTool>(ListBookingsTool.TheName)
            .WithTitle(S["List Bookings"])
            .WithDescription(S["Lists bookings with optional search, status, product, date range and paging; by default only bookings from today on. Returns title, date, people, customer, total, status and order number."])
            .WithCategory(S["Bookings"])
            .Selectable();

        services.AddCoreAITool<GetBookingTool>(GetBookingTool.TheName)
            .WithTitle(S["Get Booking"])
            .WithDescription(S["Returns one booking with its customer, travelers count, the balance still owed and when it is due, and the cancellation quote (fee percent, amount paid, refund the policy gives). Use it before canceling or charging."])
            .WithCategory(S["Bookings"])
            .Selectable();

        services.AddCoreAITool<CompleteBookingTool>(CompleteBookingTool.TheName)
            .WithTitle(S["Complete Booking"])
            .WithDescription(S["Marks a confirmed booking as completed, or as a no-show. Only a confirmed booking can be finished."])
            .WithCategory(S["Bookings"])
            .Selectable();

        services.AddCoreAITool<CancelBookingTool>(CancelBookingTool.TheName)
            .WithTitle(S["Cancel Booking"])
            .WithDescription(S["Cancels a booking, refunds the buyer the stated amount and currency (0 for no refund, refundAll for everything paid), cancels any balance still owed, frees the dates and emails the buyer. Every call needs a new idempotency key; a repeated key is refused. Cannot be undone."])
            .WithCategory(S["Bookings"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<ChargeBookingBalanceTool>(ChargeBookingBalanceTool.TheName)
            .WithTitle(S["Charge Booking Balance"])
            .WithDescription(S["Charges the balance still owed on a booking to the card its deposit was paid with, now, including after an earlier failed attempt. The amount and currency must equal the balance owed, and every call needs a new idempotency key. Fails when nothing is owed."])
            .WithCategory(S["Bookings"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<ListBookingDatesTool>(ListBookingDatesTool.TheName)
            .WithTitle(S["List Booking Dates"])
            .WithDescription(S["Lists the dates or time slots of one bookable product, or of every product in a date range (the calendar view): capacity, held, sold, remaining, price override, closed."])
            .WithCategory(S["Bookings"])
            .Selectable();

        services.AddCoreAITool<SaveBookingDateTool>(SaveBookingDateTool.TheName)
            .WithTitle(S["Save Booking Date"])
            .WithDescription(S["Adds a date or time slot to a bookable product with a capacity and optional price, or changes an existing date's capacity, price or closed flag. Capacity cannot go below what is already booked; a date is closed, never deleted."])
            .WithCategory(S["Bookings"])
            .Selectable();

        services.AddCoreAITool<SetProductBookingTool>(SetProductBookingTool.TheName)
            .WithTitle(S["Set Product Booking"])
            .WithDescription(S["Sets a bookable product's booking settings with the booking editor's rules: kind, capacity, options, nights, opening hours, days ahead, deposit, cancellation fees, request to book, travelers and the calendar that blocks it. Saved in a draft unless publishing is asked for."])
            .WithCategory(S["Bookings"])
            .Selectable();

        services.AddCoreAITool<FindBookingAvailabilityTool>(FindBookingAvailabilityTool.TheName)
            .WithTitle(S["Find Booking Availability"])
            .WithDescription(S["For a shopper: finds the bookable products with room for a number of people on the dates they pick, with a link to each product's page with the date picked."])
            .WithCategory(S["Bookings"])
            .Selectable();

        services.AddCoreAITool<AddBookingToCartTool>(AddBookingToCartTool.TheName)
            .WithTitle(S["Add Booking to Cart"])
            .WithDescription(S["Adds a bookable product for the date and option the shopper picked to their own cart, with the product page's checks, and returns the cart's link."])
            .WithCategory(S["Bookings"])
            .Selectable();

        // The booking editor checks the kind, the hours, the deposit and the cancellation fees, so the generic content
        // tools leave the part to setProductBooking.
        services.AddAIContentPartGuard(
            nameof(BookingPart),
            "the booking editor checks the booking kind, opening hours, deposit and cancellation fees",
            SetProductBookingTool.TheName);
    }
}

/// <summary>
/// Registers the AI tool that puts every booking on the Bookings calendar when the Bookings, Calendars and Orchard Core AI
/// Agent features are on. It needs Manage bookings, as the calendar's Sync button does.
/// </summary>
[Feature(BookingsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent, CalendarsConstants.Features.Calendars)]
public sealed class BookingCalendarAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookingCalendarAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BookingCalendarAIToolsStartup(IStringLocalizer<BookingCalendarAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SyncBookingCalendarTool>(SyncBookingCalendarTool.TheName)
            .WithTitle(S["Sync Booking Calendar"])
            .WithDescription(S["Adds or updates the Bookings calendar event of every booking, such as the bookings made before the Calendars feature was turned on."])
            .WithCategory(S["Bookings"])
            .Selectable();
    }
}
