using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.Bookings.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Bookings;

/// <summary>
/// Adds the Bookings Agent while the Bookings and AI features are on.
/// </summary>
[Feature(BookingsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "bookings-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Bookings Agent"];
            agent.Description = S["Works with the store's bookings: finds and reads bookings with the balance still owed and the cancellation refund, marks them completed or no-show, cancels them with a refund, charges the balance still owed, and lists, adds and changes the dates and time slots of bookable products with their capacity, price and closed flag. Hand it any job about bookings, reservations, no-shows, booking balances, or the dates and capacity of a bookable product. Pass the booking or order number, the product, the dates, the amount and currency, and the reason the user gave."];
            agent.Instructions = """
                You work with the store's bookings and the dates of bookable products.
                - Find the booking with listBookings and read it with getBooking before you complete, cancel or charge it. listBookings shows bookings from today on unless you give a date range.
                - cancelBooking refunds the amount the job states (0 for no refund, refundAll for everything paid), frees the dates and emails the buyer; it needs a new idempotency key and can't be undone. When the job doesn't say how much to refund, report the policy's refund from getBooking instead of choosing one.
                - chargeBookingBalance charges the card the deposit was paid with; pass exactly the balance and currency getBooking shows, with a new idempotency key.
                - completeBooking works only on a confirmed booking, which it marks completed or a no-show.
                - Read the dates with listBookingDates before you change one with saveBookingDate. Capacity can't go below what is already booked, and a date is closed, never deleted.
                """;

            agent.AddTools(
                ListBookingsTool.TheName,
                GetBookingTool.TheName,
                CompleteBookingTool.TheName,
                CancelBookingTool.TheName,
                ChargeBookingBalanceTool.TheName,
                ListBookingDatesTool.TheName,
                SaveBookingDateTool.TheName);
        });
    }
}
