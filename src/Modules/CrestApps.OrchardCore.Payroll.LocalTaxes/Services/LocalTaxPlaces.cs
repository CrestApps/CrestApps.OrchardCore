using System.Text;
using CrestApps.OrchardCore.Geo.Models;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Services;

/// <summary>
/// Turns the areas an address lies in into the codes the states' own lists give them. The lists and the Census Bureau
/// write names differently (HUNTINGTON TWP, Huntington township), so names are compared without their abbreviations.
/// A name that fits no entry, or entries with different codes, gives no code: nothing is guessed.
/// </summary>
internal static class LocalTaxPlaces
{
    private static readonly Dictionary<string, string> _words = new(StringComparer.Ordinal)
    {
        ["TWP"] = "TOWNSHIP",
        ["BORO"] = "BOROUGH",
        ["MT"] = "MOUNT",
        ["ST"] = "SAINT",
        ["FT"] = "FORT",
        ["N"] = "NORTH",
        ["S"] = "SOUTH",
        ["E"] = "EAST",
        ["W"] = "WEST",
        ["CO"] = "COUNTY",
    };

    private static readonly string[] _municipalityKinds = ["TOWNSHIP", "BOROUGH", "CITY", "TOWN", "MUNICIPALITY"];

    // The ways the lists and the Census Bureau end a school district's name, longest first, with the kind Ohio tells apart.
    private static readonly (string Ending, string Kind)[] _districtEndings =
    [
        (" EXEMPTED VILLAGE SCHOOL DISTRICT", "EVSD"),
        (" LOCAL SCHOOL DISTRICT", "LSD"),
        (" CITY SCHOOL DISTRICT", "CSD"),
        (" AREA SCHOOL DISTRICT", null),
        (" SCHOOL DISTRICT", null),
        (" CITY S D", "CSD"),
        (" AREA S D", null),
        (" EVSD", "EVSD"),
        (" LSD", "LSD"),
        (" CSD", "CSD"),
        (" A S D", null),
        (" ASD", null),
        (" S D", null),
        (" SD", null),
    ];

    private static readonly Lazy<ILookup<string, LocalTaxPlace>> _places = new(Load);

    /// <summary>
    /// Finds the code of an Indiana county.
    /// </summary>
    /// <param name="match">The address.</param>
    /// <returns>The code, or <see langword="null"/>.</returns>
    public static string IndianaCounty(AddressAreaMatch match)
        => Only(_places.Value["US-IN"].Where(place => Name(place.County) == County(match)));

    /// <summary>
    /// Finds the number of an Ohio school district with an income tax.
    /// </summary>
    /// <param name="match">The address.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    public static string OhioSchoolDistrict(AddressAreaMatch match)
    {
        if (match.Find(AddressAreaKind.SchoolDistrict)?.Name is not { } name)
        {
            return null;
        }

        var (district, kind) = District(name);
        var places = _places.Value["US-OH"].Where(place => District(place.SchoolDistrict) is var listed && listed.Name == district && listed.Kind == kind).ToList();

        // Districts of one name are told apart by their counties.
        return Only(places) ?? Only(places.Where(place => place.County.Split(';').Any(county => Name(county) == County(match))));
    }

    /// <summary>
    /// Finds the political subdivision code of a municipality in Pennsylvania and its school district.
    /// </summary>
    /// <param name="match">The address.</param>
    /// <returns>The code, or <see langword="null"/>.</returns>
    public static string PennsylvaniaSubdivision(AddressAreaMatch match)
    {
        if (match.Find(AddressAreaKind.CountySubdivision)?.Name is not { } name)
        {
            return null;
        }

        var municipality = Municipality(name);
        var named = _places.Value["US-PA"].Where(place => Name(place.County) == County(match) && Municipality(place.Municipality).Name == municipality.Name).ToList();
        var places = named.Where(place => Municipality(place.Municipality).Kind == municipality.Kind).ToList();

        // A municipality under home rule, such as Mount Lebanon, keeps its old kind in the state's list.
        if (places.Count == 0 && municipality.Kind == "MUNICIPALITY")
        {
            places = named;
        }

        // A municipality in one school district has one code.
        return Only(places)
            ?? (match.Find(AddressAreaKind.SchoolDistrict)?.Name is { } school
                ? Only(places.Where(place => District(place.SchoolDistrict).Name == District(school).Name))
                : null);
    }

    private static string Only(IEnumerable<LocalTaxPlace> places)
        => places.Select(place => place.Code).Distinct(StringComparer.Ordinal).Take(2).ToArray() is [var code] ? code : null;

    private static string County(AddressAreaMatch match)
        => match.Find(AddressAreaKind.County)?.Name is { } name
            ? Name(name.EndsWith(" County", StringComparison.OrdinalIgnoreCase) ? name[..^7] : name)
            : null;

    // The name and, apart from it, the kind: Newtown borough and Newtown township are two places.
    private static (string Name, string Kind) Municipality(string value)
    {
        var words = Words(value);
        var kind = words.Count > 1 && Array.IndexOf(_municipalityKinds, words[^1]) >= 0 ? words[^1] : null;

        return (string.Concat(kind is null ? words : words.Take(words.Count - 1)), kind);
    }

    private static (string Name, string Kind) District(string value)
    {
        var text = Clean(value);

        foreach (var (ending, kind) in _districtEndings)
        {
            if (text.EndsWith(ending, StringComparison.Ordinal))
            {
                return (Name(text[..^ending.Length]), kind);
            }
        }

        return (Name(text), null);
    }

    private static string Name(string value)
        => string.Concat(Words(value));

    private static List<string> Words(string value)
        => [.. Clean(value).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => _words.GetValueOrDefault(word, word))];

    // Upper-case letters and digits; an apostrophe or a period closes up, and other characters part words.
    private static string Clean(string value)
    {
        var text = new StringBuilder();

        foreach (var character in value ?? string.Empty)
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                text.Append(char.ToUpperInvariant(character));
            }
            else if (character != '\'' && text.Length > 0 && text[^1] != ' ')
            {
                text.Append(' ');
            }
        }

        return text.ToString().TrimEnd();
    }

    private static ILookup<string, LocalTaxPlace> Load()
    {
        // Orchard Core names a module's embedded files this way.
        using var stream = typeof(LocalTaxPlaces).Assembly.GetManifestResourceStream("CrestApps.OrchardCore.Payroll.LocalTaxes.Resources>local-tax-places.csv");
        using var reader = new StreamReader(stream);

        var places = new List<LocalTaxPlace>();

        reader.ReadLine();

        while (reader.ReadLine() is { } line)
        {
            if (line.Split('|') is [var state, var code, var county, var municipality, var district])
            {
                places.Add(new LocalTaxPlace(state, code, county, municipality, district));
            }
        }

        return places.ToLookup(place => place.State, StringComparer.Ordinal);
    }
}
