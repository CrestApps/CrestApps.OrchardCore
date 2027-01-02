using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Services;

/// <summary>
/// One standard of EFT files, such as Payments Canada's Standard 005. Each country, or group of countries, has its own.
/// Register one with <see cref="EftOriginationServiceCollectionExtensions.AddEftFileFormat{TFormat}"/>; the originators,
/// batches and pages then need no change.
/// </summary>
/// <remarks>
/// A format only checks and writes. Sending the file is not its work, and it never names a bank: what differs between banks
/// belongs in the format's own settings on the originator.
/// </remarks>
public interface IEftFileFormat
{
    /// <summary>
    /// Gets the name stored on the originators that use it. Never change it.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    [JsonIgnore]
    LocalizationSource DisplayName { get; }

    /// <summary>
    /// Gets the two-letter codes of the countries whose bank accounts the files reach.
    /// </summary>
    IReadOnlyCollection<string> Countries { get; }

    /// <summary>
    /// Gets the three-letter codes of the currencies the files hold.
    /// </summary>
    IReadOnlyCollection<string> Currencies { get; }

    /// <summary>
    /// Checks the format's own settings of an originator.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <returns>What is wrong, each with the setting it is about.</returns>
    IReadOnlyList<ValidationResult> ValidateOriginator(EftOriginatorProfile originator);

    /// <summary>
    /// Gets how the files of an originator are numbered.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <returns>The numbering.</returns>
    EftNumbering GetNumbering(EftOriginatorProfile originator);

    /// <summary>
    /// Checks the day the money of a file made today arrives.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <param name="date">The day the money arrives, today or later.</param>
    /// <param name="today">The site's day.</param>
    /// <returns>Why the day can't be used, or <see langword="null"/>.</returns>
    string CheckArrivalDate(EftOriginatorProfile originator, DateOnly date, DateOnly today);

    /// <summary>
    /// Gets the first day after a day money can arrive. The default is the next weekday: override it with the country's
    /// bank holidays.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The next day.</returns>
    DateOnly GetNextArrivalDate(DateOnly day)
    {
        do
        {
            day = day.AddDays(1);
        }
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);

        return day;
    }

    /// <summary>
    /// Says everything that keeps a file from being written. It is called before any full account number is read, so the
    /// numbers of the context are empty.
    /// </summary>
    /// <param name="context">What the file holds.</param>
    /// <returns>What is wrong; empty when the file can be written.</returns>
    IReadOnlyList<string> Validate(EftFileContext context);

    /// <summary>
    /// Writes a file.
    /// </summary>
    /// <param name="context">What the file holds, with full account numbers.</param>
    /// <returns>The file, or what is wrong.</returns>
    EftFile Write(EftFileContext context);
}
