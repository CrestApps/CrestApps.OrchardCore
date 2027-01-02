using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

// Where the work of a period was done, and what each place taxes of it.
public sealed partial class IncomeTaxRulesProvider
{
    /// <summary>
    /// Gets where a person works within a jurisdiction's country, when it is known: the work jurisdictions of that
    /// country, with the country itself. A period worked in several places counts at the one with the most of its work.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="jurisdiction">A jurisdiction of the country, such as CA-ON.</param>
    /// <returns>The place of work, or <see langword="null"/> when no work jurisdiction of the country is known.</returns>
    public static HashSet<string> PlaceOfWork(IncomeTaxRequest request, string jurisdiction)
    {
        ArgumentNullException.ThrowIfNull(request);

        var country = jurisdiction?.Split('-')[0];
        var work = MainPlace(request)
            .Where(candidate => candidate.StartsWith(country + "-", StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (work.Count == 0)
        {
            return null;
        }

        work.Add(country);

        return work;
    }

    // The place most of the period's work was done in, the person's own when they are equal or nothing is known: one
    // province is that of a person's employment for a pay, whose contributions and certificates can't be split.
    private static IEnumerable<string> MainPlace(IncomeTaxRequest request)
    {
        var own = request.WorkJurisdictions ?? [];
        var main = (request.Places ?? [])
            .Where(place => place is not null)
            .OrderByDescending(place => place.Share)
            .ThenByDescending(place => (place.Jurisdictions ?? []).SequenceEqual(own, StringComparer.OrdinalIgnoreCase))
            .FirstOrDefault();

        return (main?.Jurisdictions ?? own).Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction));
    }

    private static bool WorksOnlyElsewhere(IncomeTaxRequest request, string jurisdiction)
    {
        var country = jurisdiction.Split('-')[0];
        var work = MainPlace(request).ToList();

        return work.Count > 0 && work.All(candidate => !string.Equals(candidate.Split('-')[0], country, StringComparison.OrdinalIgnoreCase));
    }

    // Everywhere the person works: their place of work, and the others the period's work was done in.
    private static IEnumerable<string> WorkedIn(IncomeTaxRequest request)
        => (request.WorkJurisdictions ?? []).Concat((request.Places ?? []).SelectMany(place => place?.Jurisdictions ?? []));

    // Whether a rule by place of work taxes the part done in each place: a county's, a city's or a district's does. A
    // province's or a country's is that of the main place, on all of the pay.
    private static bool IsByEachPlace(IncomeTaxRule rule)
        => rule.ByPlaceOfWork && rule.Jurisdiction.Split('-').Length > 2;

    // The places of the period a rule by place of work taxes: its own, but for those where it gives way to another's tax.
    private static IEnumerable<IncomeTaxPlace> PlacesTaxedBy(IncomeTaxRule rule, IncomeTaxRequest request)
        => (request.Places ?? []).Where(place => (place?.Jurisdictions ?? []).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase)
            && !(rule.ExceptJurisdictions ?? []).Any(except => place.Jurisdictions.Contains(except, StringComparer.OrdinalIgnoreCase)));

    // Whether the places a rule isn't for are those of the work done, not of the person: a country's tax that leaves the
    // work done in a territory to the territory's own.
    private static bool IsByWorkDone(IncomeTaxRule rule)
        => !rule.ByPlaceOfWork && !rule.Jurisdiction.Contains('-', StringComparison.Ordinal) && rule.ExceptJurisdictions is { Count: > 0 };

    // The part of the period done where another tax takes this one's place. Only where the payer is registered: elsewhere
    // nothing would be withheld at all. With no place of work known, a person works where they live.
    private static decimal ShareLeftOut(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var registered = RegisteredIn(request);
        var except = rule.ExceptJurisdictions.Where(registered.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (except.Count == 0)
        {
            return 0m;
        }

        if (request.Places is { Count: > 0 } places)
        {
            return Math.Clamp(places.Where(place => (place?.Jurisdictions ?? []).Any(except.Contains)).Sum(place => place.Share), 0m, 1m);
        }

        var work = request.WorkJurisdictions is { Count: > 0 } known ? known : request.HomeJurisdictions ?? [];

        return work.Any(except.Contains) ? 1m : 0m;
    }

    // The part of the period a rule taxes: all of it, but for a state or city that taxes only the work done in it.
    private static decimal ShareOfWork(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        if (IsByWorkDone(rule))
        {
            return 1m - ShareLeftOut(rule, request);
        }

        if (request.Places is not { Count: > 0 } places
            || !rule.Jurisdiction.Contains('-', StringComparison.Ordinal)
            || GoesByUnemploymentState(rule, request))
        {
            return 1m;
        }

        if (rule.ByPlaceOfWork)
        {
            return IsByEachPlace(rule) ? Math.Clamp(PlacesTaxedBy(rule, request).Sum(place => place.Share), 0m, 1m) : 1m;
        }

        return (request.HomeJurisdictions ?? []).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase)
            ? 1m
            : Math.Clamp(places.Where(place => (place?.Jurisdictions ?? []).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase)).Sum(place => place.Share), 0m, 1m);
    }

    // The hours a rule taxes: those worked in its place, or all of the period's.
    private static decimal HoursFor(IncomeTaxRule rule, IncomeTaxRequest request)
        => rule.Jurisdiction.Contains('-', StringComparison.Ordinal) && (request.Places ?? []).Any(place => place?.Hours is not null)
            ? request.Places.Where(place => (place?.Jurisdictions ?? []).Contains(rule.Jurisdiction, StringComparer.OrdinalIgnoreCase)).Sum(place => place.Hours ?? 0m)
            : request.Hours ?? 0m;

    // A bonus or a commission paid alone has no hours of its own: a tax on hours is on those of the regular pay.
    private static bool IsSupplementalAlone(IncomeTaxRequest request)
        => request.SupplementalIncome?.Values.Any(amount => amount > 0) == true && request.Income?.Values.Any(amount => amount > 0) != true;
}
