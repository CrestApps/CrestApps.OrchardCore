using CrestApps.OrchardCore.OutboundRules.Reference;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Makes random contacts that are close to the edge of what is lawful: a minute before the hours end, the fourth call of a
/// day, a consent that ends tomorrow.
/// </summary>
internal static class PlannedContactGenerator
{
    private static readonly string[] _places = [.. LawTable.TimeZones.Keys.Where(place => place is not ("US" or "CA")).Order(StringComparer.Ordinal)];

    // The hours at which a law somewhere starts or ends something.
    private static readonly double[] _edges = [8, 9, 10, 12, 17, 18, 19, 20, 21, 21.5];
    private static readonly DateOnly _firstDay = new(2026, 2, 1);
    private static readonly DateOnly _lastDay = new(2027, 12, 20);

    /// <summary>
    /// Makes a contact.
    /// </summary>
    /// <param name="random">What decides.</param>
    /// <returns>The contact.</returns>
    public static PlannedContact Create(SimulationRandom random)
    {
        var place = GetPlace(random);
        var zoneId = place.TimeZoneId ?? random.Pick(LawTable.TimeZones[place.Code]);
        var atUtc = GetMoment(random, place.Code, TimeZoneInfo.FindSystemTimeZoneById(zoneId));
        var isText = random.NextBool(0.3);
        var subject = random.NextBool(0.2) ? null : random.Pick(["roof", "car"]);

        // Most contacts would be lawful but for one or two things. Otherwise nearly every one breaks some rule, and the two
        // readers would agree for the wrong reason.
        return new PlannedContact
        {
            AtUtc = atUtc,
            IsText = isText,
            Reason = random.NextBool(0.7) ? ContactReason.Selling : random.Pick(Enum.GetValues<ContactReason>()),
            Way = random.PickWeighted(
            [
                (ContactWay.ByHand, 3),
                (ContactWay.FromAList, 3),
                (ContactWay.WithAMadeVoice, 2),
                (ContactWay.FromAList | ContactWay.WithAMadeVoice, 2),
                (ContactWay.Unknown, 1),
            ]),
            Subject = subject,
            Places = random.NextBool(0.15) ? [place, GetPlace(random)] : [place],
            Agreements = [.. Enumerable.Range(0, random.Next(0, 4)).Select(_ => GetAgreement(random, atUtc, isText))],
            Earlier = [.. Enumerable.Range(0, random.NextBool(0.5) ? random.Next(1, 6) : 0).Select(_ => GetEarlier(random, atUtc))],
            SaidStopToCalls = random.NextBool(0.06),
            SaidStopToTexts = random.NextBool(0.06),
            Registry = random.PickWeighted(
            [
                (RegistryKnowledge.NotThere, 7),
                (RegistryKnowledge.There, 2),
                (RegistryKnowledge.NeverAsked, 1),
                (RegistryKnowledge.DidNotAnswer, 1),
            ]),
            RegistryAgeDays = random.NextBool(0.8) ? random.Next(0, 31) : random.Next(30, 34),
            HasNewOwner = random.NextBool(0.05),
            AskedToCallBackUtc = random.NextBool(0.1) ? null : atUtc - GetAge(random, TimeSpan.FromDays(30)),
        };
    }

    private static PossiblePlace GetPlace(SimulationRandom random)
    {
        var code = random.NextBool(0.05) ? random.Pick(["US", "CA"]) : random.Pick(_places);

        return new PossiblePlace(code, random.NextBool(0.5) ? random.Pick(LawTable.TimeZones[code]) : null);
    }

    private static DateTime GetMoment(SimulationRandom random, string place, TimeZoneInfo zone)
    {
        var day = _firstDay.AddDays(random.Next(0, _lastDay.DayNumber - _firstDay.DayNumber));

        // Holidays are rare; look for one now and then.
        for (var tries = 0; random.NextBool(0.9) && tries < 12 && !PublicHolidays.Contains(place, day); tries++)
        {
            day = random.NextBool(0.5) ? day.AddDays(1) : day;
        }

        var local = day.ToDateTime(TimeOnly.MinValue) + (random.NextBool(0.5)
            ? TimeSpan.FromHours(random.Pick(_edges)) + TimeSpan.FromSeconds(random.Pick([-60, -1, 0, 1, 60]))
            : random.NextBool(0.8)
                ? TimeSpan.FromMinutes(random.Next(10 * 60, 19 * 60))
                : TimeSpan.FromMinutes(random.Next(0, 24 * 60)));

        return TimeZoneInfo.ConvertTimeToUtc(zone.IsInvalidTime(local) ? local.AddHours(1) : local, zone);
    }

    private static Agreement GetAgreement(SimulationRandom random, DateTime atUtc, bool isText)
    {
        var deal = random.Pick(["purchase", "inquiry"]);
        var strength = random.Pick(Enum.GetValues<AgreementStrength>());
        var givenUtc = atUtc.AddMonths(-random.Pick([0, 3, 6, 18, 24])).AddMinutes(random.Pick([-1, 0, 1]) * random.Next(0, 3 * 24 * 60));

        return new Agreement(
            strength,
            strength == AgreementStrength.Implied ? deal : null,
            random.NextBool(0.85) ? isText : !isText,
            random.NextBool(0.8) ? ContactReason.Selling : random.Pick(Enum.GetValues<ContactReason>()),
            random.NextBool(0.7),
            random.NextBool(0.7),
            givenUtc > atUtc ? atUtc : givenUtc,
            random.NextBool(0.15) ? atUtc.AddMinutes(random.Pick([-60, 0, 60])) : null);
    }

    private static EarlierContact GetEarlier(SimulationRandom random, DateTime atUtc)
        => new(
            atUtc - GetAge(random, random.Pick([TimeSpan.FromHours(8), TimeSpan.FromHours(24)])),
            random.NextBool(0.1) ? null : random.Pick(["roof", "car"]),
            random.NextBool(0.3));

    // Somewhere inside a limit, or right at its edge.
    private static TimeSpan GetAge(SimulationRandom random, TimeSpan limit)
        => random.NextBool(0.7)
            ? random.NextDuration(TimeSpan.Zero, limit)
            : limit + TimeSpan.FromSeconds(random.Pick([-1, 0, 1]));
}
