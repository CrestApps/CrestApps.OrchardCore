using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Geo.Models;
using CrestApps.OrchardCore.Geo.Services;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Teams.Services;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Services;

/// <summary>
/// Suggests a person's local tax codes from their home and work address. It changes nothing: a person confirms each code.
/// </summary>
public sealed class LocalTaxSuggestionService
{
    private readonly IAddressAreaProvider _areas;
    private readonly IIncomeTaxRuleManager _rules;
    private readonly ILocalTaxCodeRuleManager _codes;
    private readonly IEmployerManager _employers;
    private readonly ITeamManager _teams;
    private readonly IPayrollHomeJurisdictionResolver _homes;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalTaxSuggestionService"/> class.
    /// </summary>
    /// <param name="areas">Finds the areas of an address.</param>
    /// <param name="rules">The tax rules.</param>
    /// <param name="codes">How each state's codes are found.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="teams">The teams a work site is one of, when they are on.</param>
    /// <param name="teamsFeatures">Whether Payroll's card on teams is on.</param>
    /// <param name="homes">Where payroll takes a person to live.</param>
    public LocalTaxSuggestionService(
        IAddressAreaProvider areas,
        IIncomeTaxRuleManager rules,
        ILocalTaxCodeRuleManager codes,
        IEmployerManager employers,
        IEnumerable<ITeamManager> teams,
        IEnumerable<PayrollTeamsFeature> teamsFeatures,
        IPayrollHomeJurisdictionResolver homes)
    {
        _areas = areas;
        _rules = rules;
        _codes = codes;
        _employers = employers;
        _teams = teamsFeatures.Any() ? teams.FirstOrDefault() : null;
        _homes = homes;
    }

    /// <summary>
    /// Gets the addresses a person's local taxes go by on a day.
    /// </summary>
    /// <param name="profile">The pay profile.</param>
    /// <param name="on">The day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The addresses.</returns>
    public async Task<LocalTaxAddresses> GetAddressesAsync(EmployeePayProfile profile, DateOnly on, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        // A state such as Indiana goes by the home of January 1 for the whole year.
        var home = profile.HomeAddressOn(on);
        var january = profile.HomeAddressOn(new DateOnly(on.Year, 1, 1));

        if (StateOf(home) is { } state && StateOf(january) == state && (await _codes.FindForAsync(on, cancellationToken)).Any(rule => rule.HomeOfJanuary1 && rule.Jurisdiction == state))
        {
            home = january;
        }

        if (!string.IsNullOrEmpty(profile.WorkSiteTeamId) && _teams is not null
            && (await _teams.FindByIdAsync(profile.WorkSiteTeamId, cancellationToken))?.Address is { } site && !string.IsNullOrWhiteSpace(site.AddressLine1))
        {
            return new LocalTaxAddresses(home, site, true);
        }

        var employer = string.IsNullOrEmpty(profile.EmployerId) ? null : await _employers.FindByIdAsync(profile.EmployerId, cancellationToken);

        return new LocalTaxAddresses(home, employer?.Address, false);
    }

    /// <summary>
    /// Looks up a person's addresses and suggests the codes of the certificates.
    /// </summary>
    /// <param name="profile">The pay profile.</param>
    /// <param name="on">The day the codes are for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was found.</returns>
    /// <exception cref="GeoProviderException">The lookup could not be made.</exception>
    public async Task<LocalTaxLookup> LookUpAsync(EmployeePayProfile profile, DateOnly on, CancellationToken cancellationToken = default)
    {
        var addresses = await GetAddressesAsync(profile, on, cancellationToken);
        var home = await FindAsync(addresses.Home, cancellationToken);
        var work = await FindAsync(addresses.Work, cancellationToken);
        var rules = (await _rules.ListAsync(cancellationToken)).Where(rule => rule.AppliesOn(on)).ToList();
        var codes = await _codes.FindForAsync(on, cancellationToken);
        var suggestions = Suggest(StateOf(addresses.Home), home, StateOf(addresses.Work), work, rules, codes)
            .Select(suggestion =>
            {
                var certificate = profile.ElectionOn(suggestion.Jurisdiction, on);

                return suggestion with { HasCertificate = certificate is not null, Current = certificate?.Values?.GetValueOrDefault(suggestion.Field) };
            })
            .ToList();

        return new LocalTaxLookup(home, work, suggestions, await ListRulesAsync(profile, on, (StateOf(addresses.Home), home), (StateOf(addresses.Work), work), rules, codes, cancellationToken));
    }

    /// <summary>
    /// Puts codes a person confirmed on new certificates, each a copy of the state's latest one.
    /// </summary>
    /// <param name="profile">The pay profile, which the caller saves.</param>
    /// <param name="codes">The codes: the state, the field and the code.</param>
    /// <param name="from">The day they start.</param>
    /// <param name="enteredBy">Who confirmed them.</param>
    /// <param name="nowUtc">The time.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many certificates were added; none when a code isn't one the rules know.</returns>
    public async Task<int> ApplyAsync(EmployeePayProfile profile, IReadOnlyCollection<(string Jurisdiction, string Field, string Code)> codes, DateOnly from, string enteredBy, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(codes);

        var rules = (await _rules.ListAsync(cancellationToken)).Where(rule => rule.AppliesOn(from)).ToList();

        if (codes.Any(code => !IsKnown(rules, code.Jurisdiction, code.Field, code.Code) || profile.ElectionOn(code.Jurisdiction, from) is null))
        {
            return 0;
        }

        var added = 0;

        foreach (var state in codes.GroupBy(code => code.Jurisdiction, StringComparer.Ordinal))
        {
            var values = new Dictionary<string, string>(profile.ElectionOn(state.Key, from).Values ?? [], StringComparer.Ordinal);

            foreach (var (_, field, code) in state)
            {
                values[field] = code;
            }

            profile.Elections.Add(new TaxElection { Jurisdiction = state.Key, EffectiveFrom = from, Values = values, EnteredBy = enteredBy, EnteredUtc = nowUtc });
            added++;
        }

        return added;
    }

    internal static IReadOnlyList<LocalTaxSuggestion> Suggest(string homeState, AddressAreaMatch home, string workState, AddressAreaMatch work, IReadOnlyCollection<IncomeTaxRule> rules, IEnumerable<LocalTaxCodeRule> codes)
    {
        var suggestions = new List<LocalTaxSuggestion>();

        foreach (var code in codes)
        {
            var state = code.Jurisdiction;

            if (homeState == state)
            {
                if (code.Home != LocalTaxCodeSource.None && !HasNoCodes(code, home))
                {
                    AddFound(code, IncomeTaxLocalCodes.HomeField, code.Home, home, code.UnlistedHomeHasNoTax ? LocalTaxOutcome.NoTax : LocalTaxOutcome.NotListed);
                }
            }
            else if (workState == state && homeState is not null)
            {
                // Someone who lives in another state has one code for that, or the code of the work.
                if (!string.IsNullOrEmpty(code.NonresidentCode))
                {
                    Add(state, IncomeTaxLocalCodes.HomeField, home, homeState, code.NonresidentCode, LocalTaxOutcome.NotListed);
                }
                else if (code.Nonresident != LocalTaxCodeSource.None)
                {
                    AddFound(code, IncomeTaxLocalCodes.HomeField, code.Nonresident, work, LocalTaxOutcome.NotListed);
                }
            }

            if (workState == state && code.Work != LocalTaxCodeSource.None && !HasNoCodes(code, work))
            {
                AddFound(code, IncomeTaxLocalCodes.WorkField, code.Work, work, LocalTaxOutcome.NotListed);
            }
        }

        return suggestions;

        void AddFound(LocalTaxCodeRule code, string field, LocalTaxCodeSource source, AddressAreaMatch match, LocalTaxOutcome otherwise)
            => Add(code.Jurisdiction, field, match, PlaceOf(source, match), match is null ? null : CodeOf(code, source, match, rules), otherwise);

        void Add(string state, string field, AddressAreaMatch match, string place, string code, LocalTaxOutcome otherwise)
        {
            // A state without rules on the day has nothing to go by a code.
            if (!rules.Any(rule => IsOf(rule, state) && IncomeTaxLocalCodes.Has(rule)))
            {
                return;
            }

            suggestions.Add(code is not null && IsKnown(rules, state, field, code)
                ? new LocalTaxSuggestion(state, field, place, code, LocalTaxOutcome.Found)
                : new LocalTaxSuggestion(state, field, place, null, match is null ? LocalTaxOutcome.NoAddress : otherwise));
        }
    }

    private static bool HasNoCodes(LocalTaxCodeRule code, AddressAreaMatch match)
        => match?.Find(AddressAreaKind.County)?.Code is { } county && (code.CountiesWithoutCodes ?? []).Contains(county);

    // The place as the page names it.
    private static string PlaceOf(LocalTaxCodeSource source, AddressAreaMatch match)
        => source switch
        {
            LocalTaxCodeSource.SchoolDistrictList => NameOf(match, AddressAreaKind.SchoolDistrict),
            LocalTaxCodeSource.MunicipalityFips => NameOf(match, AddressAreaKind.Municipality),
            LocalTaxCodeSource.SubdivisionList => SubdivisionName(match),
            _ => NameOf(match, AddressAreaKind.County),
        };

    private static string CodeOf(LocalTaxCodeRule code, LocalTaxCodeSource source, AddressAreaMatch match, IEnumerable<IncomeTaxRule> rules)
        => source switch
        {
            LocalTaxCodeSource.CountyName => CodeWritten(rules, code.Jurisdiction, NameOf(match, AddressAreaKind.County)),
            LocalTaxCodeSource.MunicipalityFips => match.Find(AddressAreaKind.Municipality) is { } municipality ? municipality.Code?[2..] : code.NoMunicipalityCode,
            _ => LocalTaxPlaces.Find(source, code.Places, match),
        };

    internal static bool IsKnown(IEnumerable<IncomeTaxRule> rules, string state, string field, string code)
    {
        string[] kinds = field switch
        {
            IncomeTaxLocalCodes.HomeField => [IncomeTaxLocalCodes.Rate, IncomeTaxLocalCodes.WageRate],
            IncomeTaxLocalCodes.WorkField => [IncomeTaxLocalCodes.WorkRate, IncomeTaxLocalCodes.Yearly],
            _ => [],
        };

        return !string.IsNullOrWhiteSpace(code) && rules.Any(rule => IsOf(rule, state) && rule.Parameters is { } parameters && kinds.Any(kind => parameters.ContainsKey($"{kind}.{code}")));
    }

    private async Task<IReadOnlyList<LocalTaxRuleAtAddress>> ListRulesAsync(EmployeePayProfile profile, DateOnly on, (string State, AddressAreaMatch Match) home, (string State, AddressAreaMatch Match) work, List<IncomeTaxRule> rules, IReadOnlyList<LocalTaxCodeRule> codes, CancellationToken cancellationToken)
    {
        var found = new List<LocalTaxRuleAtAddress>();
        var homes = await _homes.ResolveAsync(profile, on, cancellationToken);
        var works = await PayrollWorkSites.JurisdictionsAsync(_teams, _employers, profile, null, cancellationToken);

        foreach (var (address, isHome, places) in new[] { (home, true, homes), (work, false, (IReadOnlyList<string>)works) })
        {
            var jurisdictions = JurisdictionsOf(address.State, address.Match, codes);

            found.AddRange(rules
                .Where(rule => jurisdictions.Contains(rule.Jurisdiction) && !IncomeTaxLocalCodes.Has(rule))
                .GroupBy(rule => rule.Jurisdiction, StringComparer.OrdinalIgnoreCase)
                .Select(group => new LocalTaxRuleAtAddress(group.Key, group.First().Name, isHome, places.Contains(group.Key, StringComparer.OrdinalIgnoreCase))));
        }

        return found;
    }

    // The codes a rule of the address's city or county would have.
    internal static HashSet<string> JurisdictionsOf(string state, AddressAreaMatch match, IEnumerable<LocalTaxCodeRule> codes)
    {
        var jurisdictions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (state is null || match?.Find(AddressAreaKind.County) is not { } county)
        {
            return jurisdictions;
        }

        jurisdictions.Add($"{state}-{PayrollHomeJurisdictions.CityCode(county.Name)}");

        // A rule named for a city that levies its tax in the whole of the county.
        if (codes.FirstOrDefault(code => code.Jurisdiction == state)?.CityOfCounty?.TryGetValue(county.Code ?? string.Empty, out var city) == true)
        {
            jurisdictions.Add(city);
        }

        // Columbus city, Newark city, Huntington city: the last word is the kind of place.
        if (match.Find(AddressAreaKind.Municipality)?.Name is { } name)
        {
            var end = name.LastIndexOf(' ');

            jurisdictions.Add($"{state}-{PayrollHomeJurisdictions.CityCode(end > 0 ? name[..end] : name)}");
        }

        return jurisdictions;
    }

    private async Task<AddressAreaMatch> FindAsync(Address address, CancellationToken cancellationToken)
        => address is not null && await _areas.FindAsync(address, cancellationToken) is [var match] ? match : null;

    private static string StateOf(Address address)
        => string.IsNullOrWhiteSpace(address?.Region) || (address.Country is { Length: > 0 } country && !string.Equals(country.Trim(), "US", StringComparison.OrdinalIgnoreCase))
            ? null
            : "US-" + address.Region.Trim().ToUpperInvariant();

    private static bool IsOf(IncomeTaxRule rule, string state)
        => rule.Jurisdiction is { } jurisdiction
            && jurisdiction.StartsWith(state, StringComparison.OrdinalIgnoreCase)
            && (jurisdiction.Length == state.Length || jurisdiction[state.Length] == '-');

    // A code that is a name, as the rule writes it.
    private static string CodeWritten(IEnumerable<IncomeTaxRule> rules, string state, string name)
        => name is null
            ? null
            : rules.Where(rule => IsOf(rule, state) && rule.Parameters is not null)
                .SelectMany(rule => rule.Parameters.Keys)
                .FirstOrDefault(key => string.Equals(key, $"{IncomeTaxLocalCodes.Rate}.{name}", StringComparison.OrdinalIgnoreCase))?[(IncomeTaxLocalCodes.Rate.Length + 1)..];

    private static string NameOf(AddressAreaMatch match, AddressAreaKind kind)
        => match?.Find(kind)?.Name;

    private static string SubdivisionName(AddressAreaMatch match)
        => match is null ? null : string.Join(", ", new[] { NameOf(match, AddressAreaKind.CountySubdivision), NameOf(match, AddressAreaKind.SchoolDistrict), NameOf(match, AddressAreaKind.County) }.Where(name => name is not null));
}
