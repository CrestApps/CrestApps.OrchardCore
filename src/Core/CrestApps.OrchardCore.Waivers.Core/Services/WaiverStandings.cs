using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Waivers.Models;
using NodaTime;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Works out where a person stands with a document from the signatures given for them: the one rule the compliance
/// service, the pages and the reports share.
/// </summary>
public static class WaiverStandings
{
    /// <summary>
    /// Works out where a person stands with a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="signatures">The signatures given for the person; those of other documents are ignored.</param>
    /// <param name="utcNow">The current time, in UTC.</param>
    /// <param name="timeZoneId">The time zone a season starts in, the site's.</param>
    /// <returns>Where the person stands.</returns>
    public static WaiverStanding Evaluate(WaiverDocument document, IEnumerable<WaiverSignature> signatures, DateTime utcNow, string timeZoneId)
    {
        ArgumentNullException.ThrowIfNull(document);

        var latest = signatures?
            .Where(signature => signature.DocumentId == document.ItemId && signature.WithdrawnUtc is null)
            .OrderByDescending(signature => signature.SignedUtc)
            .FirstOrDefault();

        if (latest is null)
        {
            return new WaiverStanding
            {
                Document = document,
                State = WaiverStandingState.NotSigned,
            };
        }

        var validUntil = GetValidUntilUtc(document.ResignInterval, latest.SignedUtc, timeZoneId);

        if (latest.VersionNumber < GetMinimumVersion(document))
        {
            return new WaiverStanding
            {
                Document = document,
                State = WaiverStandingState.SignAgain,
                SignAgainReason = WaiverSignAgainReason.NewVersion,
                Signature = latest,
                ValidUntilUtc = validUntil,
            };
        }

        if (validUntil <= utcNow)
        {
            return new WaiverStanding
            {
                Document = document,
                State = WaiverStandingState.SignAgain,
                SignAgainReason = WaiverSignAgainReason.IntervalPassed,
                Signature = latest,
                ValidUntilUtc = validUntil,
            };
        }

        return new WaiverStanding
        {
            Document = document,
            State = WaiverStandingState.Signed,
            Signature = latest,
            ValidUntilUtc = validUntil,
        };
    }

    /// <summary>
    /// Gets the oldest version a signature must be of to count: the newest version that asks everyone to sign again.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The version number, or 0 when the document has no version.</returns>
    public static int GetMinimumVersion(WaiverDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.Versions is not { Count: > 0 } versions)
        {
            return 0;
        }

        var minimum = versions[0].Number;

        foreach (var version in versions)
        {
            if (version.RequiresResign && version.Number > minimum)
            {
                minimum = version.Number;
            }
        }

        return minimum;
    }

    /// <summary>
    /// Gets when a signature stops counting under a re-sign interval.
    /// </summary>
    /// <param name="interval">The interval.</param>
    /// <param name="signedUtc">When it was signed, in UTC.</param>
    /// <param name="timeZoneId">The time zone a season starts in.</param>
    /// <returns>The time, in UTC, or <see langword="null"/> when it counts until a new version asks for a new one.</returns>
    public static DateTime? GetValidUntilUtc(WaiverResignInterval interval, DateTime signedUtc, string timeZoneId)
    {
        var signed = DateTime.SpecifyKind(signedUtc, DateTimeKind.Utc);

        return interval?.Kind switch
        {
            WaiverResignIntervalKind.Days when interval.Value > 0 => signed.AddDays(interval.Value),
            WaiverResignIntervalKind.Months when interval.Value > 0 => signed.AddMonths(interval.Value),
            WaiverResignIntervalKind.Season => GetNextSeasonStartUtc(interval, signed, timeZoneId),
            _ => null,
        };
    }

    /// <summary>
    /// Gets whether a day of the year can start a season: a real day in every year, so never February 29.
    /// </summary>
    /// <param name="month">The month, from 1 to 12.</param>
    /// <param name="day">The day of the month.</param>
    /// <returns><see langword="true"/> when the day exists every year.</returns>
    public static bool IsValidSeasonStart(int month, int day)
        => month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2001, month);

    private static DateTime GetNextSeasonStartUtc(WaiverResignInterval interval, DateTime signedUtc, string timeZoneId)
    {
        var zone = CalendarTime.GetZone(timeZoneId);
        var signedOn = Instant.FromDateTimeUtc(signedUtc).InZone(zone).Date;
        var month = Math.Clamp(interval.SeasonStartMonth, 1, 12);
        var day = Math.Clamp(interval.SeasonStartDay, 1, DateTime.DaysInMonth(2001, month));
        var start = new LocalDate(signedOn.Year, month, day);

        if (start <= signedOn)
        {
            start = new LocalDate(signedOn.Year + 1, month, day);
        }

        return CalendarTime.ToUtc(start.AtMidnight(), zone);
    }
}
