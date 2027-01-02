using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Bookings.AI;

/// <summary>
/// Says which booking a call cancels or charges and how much money moves, before a person allows it.
/// </summary>
internal sealed class BookingCallDescriber : IAIToolCallDescriber
{
    private readonly IBookingStore _bookings;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookingCallDescriber"/> class.
    /// </summary>
    /// <param name="bookings">The bookings.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BookingCallDescriber(
        IBookingStore bookings,
        IStringLocalizer<BookingCallDescriber> stringLocalizer)
    {
        _bookings = bookings;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        // The permission to manage bookings, which the access rule asks for, opens every booking.
        var id = BookingsAIToolBase.ReadString(arguments, "bookingId");

        if (id is null || await _bookings.FindByIdAsync(id, cancellationToken) is not { } booking)
        {
            return S["This will be refused: no booking has the id '{0}'.", id];
        }

        return toolName switch
        {
            CancelBookingTool.TheName => await DescribeCancelAsync(arguments, booking, cancellationToken),
            ChargeBookingBalanceTool.TheName => await DescribeChargeAsync(arguments, booking, cancellationToken),
            _ => null,
        };
    }

    private async Task<string> DescribeCancelAsync(AIFunctionArguments arguments, Booking booking, CancellationToken cancellationToken)
    {
        if (booking.Status is not (BookingStatus.Confirmed or BookingStatus.Requested or BookingStatus.Held))
        {
            return S["This will be refused: booking '{0}' can't be canceled any more.", booking.Title];
        }

        if (!BookingsAIToolBase.TryReadDecimal(arguments, "refundAmount", out var amount) || amount is not >= 0m)
        {
            return null;
        }

        var service = arguments.Services.GetRequiredService<BookingService>();
        var all = BookingsAIToolBase.ReadBool(arguments, "restOfSeries") == true;
        IReadOnlyList<Booking> canceling = all ? [.. await service.ListRestOfSeriesAsync(booking, cancellationToken)] : [booking];
        var paid = (await service.QuoteCancellationAsync([.. canceling], cancellationToken)).Paid;

        if (amount > paid)
        {
            return S["This will be refused: only {0} was paid for booking '{1}'.", AIToolCallText.Money(paid, booking.Currency), booking.Title];
        }

        if ((BookingsAIToolBase.ReadBool(arguments, "refundAll") == true) != (amount > 0m && amount == paid))
        {
            return S["This will be refused: {0} is everything paid for booking '{1}', and the amount and what the call says about it don't agree.", AIToolCallText.Money(paid, booking.Currency), booking.Title];
        }

        var what = canceling.Count == 1
            ? S["Cancel booking '{0}'.", booking.Title].Value
            : S["Cancel booking '{0}' and the later times of its series, {1} in all.", booking.Title, canceling.Count].Value;

        return what + " " + (amount == 0m
            ? S["Nothing of the {0} paid is given back.", AIToolCallText.Money(paid, booking.Currency)]
            : S["{0} of the {1} paid is given back.", AIToolCallText.Money(amount.Value, booking.Currency), AIToolCallText.Money(paid, booking.Currency)]).Value + " " + S["The buyer is told."].Value;
    }

    private async Task<string> DescribeChargeAsync(AIFunctionArguments arguments, Booking booking, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(booking.OrderId) ||
            await arguments.Services.GetRequiredService<IBookingBalanceStore>().FindByOrderAsync(booking.OrderId, cancellationToken) is not { Status: BookingBalanceStatus.Scheduled or BookingBalanceStatus.Failed } balance)
        {
            return S["This will be refused: nothing is owed on booking '{0}'.", booking.Title];
        }

        return BookingsAIToolBase.TryReadDecimal(arguments, "amount", out var amount) && amount == balance.Amount
            ? S["Charge the saved card {0}, the balance owed on booking '{1}'.", AIToolCallText.Money(balance.Amount, balance.Currency), booking.Title]
            : S["This will be refused: {0} is owed on booking '{1}', and the amount given is not that.", AIToolCallText.Money(balance.Amount, balance.Currency), booking.Title];
    }
}
