using System.Globalization;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.ViewModels;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// The rules of the Booking part's editor: how a part fills the editor's fields, and how the posted fields are checked
/// and applied to the part. The part's display driver and the <c>setProductBooking</c> AI tool both use them.
/// </summary>
internal static class BookingPartEditorRules
{
    /// <summary>
    /// The most times a time slot booked to repeat takes place.
    /// </summary>
    public const int MaxSeriesLength = 104;

    /// <summary>
    /// The most hours a waitlist offer stays open.
    /// </summary>
    public const int MaxOfferHours = 720;

    /// <summary>
    /// Fills the editor's fields from a part. Every day of the week gets a row, open or not, as the editor shows them.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="model">The editor's fields.</param>
    public static void Fill(BookingPart part, BookingPartViewModel model)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(model);

        model.Kind = part.Kind;
        model.Capacity = part.Capacity;
        model.PricePerPerson = part.PricePerPerson;
        model.Occupancies = [.. (part.Occupancies ?? []).Select(occupancy => new BookingOccupancyViewModel
        {
            Id = occupancy.Id,
            Label = occupancy.Label,
            People = occupancy.People,
            PriceAdjustment = occupancy.PriceAdjustment == 0m ? null : occupancy.PriceAdjustment.ToString(CultureInfo.InvariantCulture),
        })];
        model.MinNights = part.MinNights;
        model.MaxNights = part.MaxNights;
        model.WeekendPrice = part.WeekendPrice?.ToString(CultureInfo.InvariantCulture);
        model.Hours = [.. Enum.GetValues<DayOfWeek>().Select(day => (part.Hours ?? []).FirstOrDefault(hours => hours.Day == day) is { } hours
            ? new BookingHoursViewModel { Day = day, Open = true, Opens = hours.Opens, Closes = hours.Closes }
            : new BookingHoursViewModel { Day = day, Opens = "09:00", Closes = "17:00" })];
        model.SlotMinutes = part.SlotMinutes;
        model.MaxOccurrences = part.MaxOccurrences;
        model.DaysAhead = part.DaysAhead;
        model.DepositPercent = part.DepositPercent == 0m ? null : part.DepositPercent.ToString(CultureInfo.InvariantCulture);
        model.BalanceDueDaysBefore = part.BalanceDueDaysBefore;
        model.CancellationTiers = [.. (part.CancellationTiers ?? []).OrderByDescending(tier => tier.DaysBefore).Select(tier => new BookingCancellationTierViewModel
        {
            DaysBefore = tier.DaysBefore,
            FeePercent = tier.FeePercent.ToString(CultureInfo.InvariantCulture),
        })];
        model.RequestToBook = part.RequestToBook;
        model.AskForTravelers = part.AskForTravelers;
        model.Waitlist = part.Waitlist;
        model.WaitlistOfferHours = part.WaitlistOfferHours;
    }

    /// <summary>
    /// Checks the editor's fields and applies them to a part, as a post of the editor does. Numbers out of range are kept
    /// in range; a field that can't be read is reported, and the rest still applies.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="model">The editor's fields.</param>
    /// <param name="S">The localizer of the messages.</param>
    /// <returns>The problems, each with the editor field it is about; empty when the fields are valid.</returns>
    public static IReadOnlyList<(string Field, LocalizedString Message)> Apply(BookingPart part, BookingPartViewModel model, IStringLocalizer S)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(S);

        var problems = new List<(string Field, LocalizedString Message)>();

        part.Kind = Enum.IsDefined(model.Kind) ? model.Kind : BookingKind.Departure;
        part.Capacity = Math.Max(0, model.Capacity);
        part.PricePerPerson = model.PricePerPerson;
        part.MinNights = Math.Max(1, model.MinNights);
        part.MaxNights = Math.Max(part.MinNights, model.MaxNights);
        part.SlotMinutes = Math.Clamp(model.SlotMinutes, 5, 24 * 60);

        // A series takes place at least twice; fewer means a time can't be booked to repeat.
        part.MaxOccurrences = model.MaxOccurrences < 2 ? 0 : Math.Min(model.MaxOccurrences, MaxSeriesLength);
        part.DaysAhead = Math.Clamp(model.DaysAhead, 1, 730);
        part.BalanceDueDaysBefore = Math.Max(0, model.BalanceDueDaysBefore);
        part.RequestToBook = model.RequestToBook;
        part.AskForTravelers = model.AskForTravelers;

        // A waitlist is for a departure's dates, whose places are fixed and fill up.
        part.Waitlist = part.Kind == BookingKind.Departure && model.Waitlist;
        part.WaitlistOfferHours = Math.Clamp(model.WaitlistOfferHours, 1, MaxOfferHours);

        // An occupancy keeps its id, so carts holding it still match.
        var occupancies = new List<BookingOccupancy>();

        foreach (var row in (model.Occupancies ?? []).Where(row => !string.IsNullOrWhiteSpace(row.Label)))
        {
            if (!TryParse(row.PriceAdjustment, out var adjustment, allowNegative: true))
            {
                problems.Add((nameof(model.Occupancies), S["Enter an option's price change as a number, such as 300 or -150."]));
            }

            occupancies.Add(new BookingOccupancy
            {
                Id = string.IsNullOrEmpty(row.Id) ? global::OrchardCore.IdGenerator.GenerateId() : row.Id,
                Label = row.Label.Trim(),
                People = Math.Clamp(row.People ?? 1, 1, 50),
                PriceAdjustment = adjustment,
            });
        }

        part.Occupancies = occupancies;

        if (!TryParse(model.WeekendPrice, out var weekend, allowNegative: false))
        {
            problems.Add((nameof(model.WeekendPrice), S["Enter the weekend price as a number, such as 140."]));
        }

        part.WeekendPrice = string.IsNullOrWhiteSpace(model.WeekendPrice) ? null : weekend;

        if (!TryParse(model.DepositPercent, out var deposit, allowNegative: false) || deposit >= 100m)
        {
            problems.Add((nameof(model.DepositPercent), S["Enter the deposit as a percent below 100, such as 15, or leave it empty to be paid in full."]));
        }

        part.DepositPercent = Math.Clamp(deposit, 0m, 99m);

        part.Hours = [.. (model.Hours ?? [])
            .Where(hours => hours.Open && IsTime(hours.Opens) && IsTime(hours.Closes) && string.CompareOrdinal(hours.Opens, hours.Closes) < 0)
            .Select(hours => new BookingOpeningHours { Day = hours.Day, Opens = hours.Opens, Closes = hours.Closes })];

        if (part.Kind == BookingKind.TimeSlot && part.Hours.Count == 0)
        {
            problems.Add((nameof(model.Hours), S["Open at least one day, with when its first slot starts and its last one ends."]));
        }

        var tiers = new List<BookingCancellationTier>();

        foreach (var row in (model.CancellationTiers ?? []).Where(row => row.DaysBefore is not null || !string.IsNullOrWhiteSpace(row.FeePercent)))
        {
            if (row.DaysBefore is not >= 0 || !TryParse(row.FeePercent, out var fee, allowNegative: false) || fee > 100m)
            {
                problems.Add((nameof(model.CancellationTiers), S["Give each cancellation rule its days before the date and a fee from 0 to 100 percent."]));

                continue;
            }

            tiers.Add(new BookingCancellationTier { DaysBefore = row.DaysBefore.Value, FeePercent = fee });
        }

        part.CancellationTiers = [.. tiers.OrderByDescending(tier => tier.DaysBefore)];

        return problems;
    }

    /// <summary>
    /// Gets whether a text is a time of day the editor accepts (<c>HH:mm</c>).
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsTime(string value)
        => TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static bool TryParse(string value, out decimal amount, bool allowNegative)
    {
        amount = 0m;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out amount) && (allowNegative || amount >= 0m);
    }
}
