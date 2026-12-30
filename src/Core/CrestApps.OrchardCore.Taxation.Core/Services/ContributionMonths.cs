using System.Globalization;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// The months of a year a person owes a contribution for, such as a pension plan they join at an age and may stop paying:
/// from the month of one date of their certificate to the month of another, both included.
/// </summary>
/// <param name="First">The first month owed, from 1; 13 when none of the year's is.</param>
/// <param name="Last">The last month owed, to 12; 0 when none of the year's is.</param>
public readonly record struct ContributionMonths(int First, int Last)
{
    /// <summary>
    /// The field of a certificate with a date in the first month owed.
    /// </summary>
    public const string FromField = "ContributionsFrom";

    /// <summary>
    /// The field of a certificate with a date in the last month owed.
    /// </summary>
    public const string ToField = "ContributionsTo";

    /// <summary>
    /// Gets all twelve months.
    /// </summary>
    public static ContributionMonths AllYear => new(1, 12);

    /// <summary>
    /// Gets how many months are owed.
    /// </summary>
    public int Count => Math.Max(0, Last - First + 1);

    /// <summary>
    /// Gets the part of the year owed, from 0 to 1.
    /// </summary>
    public decimal Share => Count / 12m;

    /// <summary>
    /// Reads a certificate for a year.
    /// </summary>
    /// <param name="certificate">The certificate, or <see langword="null"/>.</param>
    /// <param name="year">The year.</param>
    /// <returns>The months owed; all twelve without dates.</returns>
    public static ContributionMonths Of(IncomeTaxElection certificate, int year)
    {
        var from = DateOf(certificate, FromField);
        var to = DateOf(certificate, ToField);

        return new(
            from is null || from.Value.Year < year ? 1 : from.Value.Year > year ? 13 : from.Value.Month,
            to is null || to.Value.Year > year ? 12 : to.Value.Year < year ? 0 : to.Value.Month);
    }

    /// <summary>
    /// Gets whether a month is owed.
    /// </summary>
    /// <param name="month">The month, from 1 to 12.</param>
    /// <returns>Whether it is.</returns>
    public bool Includes(int month)
        => month >= First && month <= Last;

    private static DateOnly? DateOf(IncomeTaxElection certificate, string name)
        => DateOnly.TryParseExact(certificate?.Value(name), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
