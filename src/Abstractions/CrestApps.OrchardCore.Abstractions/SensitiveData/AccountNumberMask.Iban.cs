using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.SensitiveData;

/// <summary>
/// The IBANs: two letters for the country, two check digits and the account, in groups or in a row.
/// </summary>
public static partial class AccountNumberMask
{
    private const int MinIbanLength = 15;
    private const int MaxIbanLength = 34;

    // How many letters and digits the IBANs of each country have, from the registry SWIFT keeps for ISO 13616.
    private static readonly Dictionary<string, int> _ibanLengths = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AD"] = 24, ["AE"] = 23, ["AL"] = 28, ["AT"] = 20, ["AZ"] = 28, ["BA"] = 20, ["BE"] = 16, ["BG"] = 22,
        ["BH"] = 22, ["BI"] = 27, ["BR"] = 29, ["BY"] = 28, ["CH"] = 21, ["CR"] = 22, ["CY"] = 28, ["CZ"] = 24,
        ["DE"] = 22, ["DJ"] = 27, ["DK"] = 18, ["DO"] = 28, ["EE"] = 20, ["EG"] = 29, ["ES"] = 24, ["FI"] = 18,
        ["FK"] = 18, ["FO"] = 18, ["FR"] = 27, ["GB"] = 22, ["GE"] = 22, ["GI"] = 23, ["GL"] = 18, ["GR"] = 27,
        ["GT"] = 28, ["HN"] = 28, ["HR"] = 21, ["HU"] = 28, ["IE"] = 22, ["IL"] = 23, ["IQ"] = 23, ["IS"] = 26,
        ["IT"] = 27, ["JO"] = 30, ["KW"] = 30, ["KZ"] = 20, ["LB"] = 28, ["LC"] = 32, ["LI"] = 21, ["LT"] = 20,
        ["LU"] = 20, ["LV"] = 21, ["LY"] = 25, ["MC"] = 27, ["MD"] = 24, ["ME"] = 22, ["MK"] = 19, ["MN"] = 20,
        ["MR"] = 27, ["MT"] = 31, ["MU"] = 30, ["NI"] = 28, ["NL"] = 18, ["NO"] = 15, ["OM"] = 23, ["PK"] = 24,
        ["PL"] = 28, ["PS"] = 29, ["PT"] = 25, ["QA"] = 29, ["RO"] = 24, ["RS"] = 22, ["RU"] = 33, ["SA"] = 24,
        ["SC"] = 31, ["SD"] = 18, ["SE"] = 24, ["SI"] = 19, ["SK"] = 24, ["SM"] = 27, ["SO"] = 23, ["ST"] = 25,
        ["SV"] = 28, ["TL"] = 23, ["TN"] = 24, ["TR"] = 26, ["UA"] = 29, ["VA"] = 22, ["VG"] = 24, ["XK"] = 20,
        ["YE"] = 30,
    };

    /// <summary>
    /// Gets whether a text holds an IBAN, alone or among other words: one with the length its country uses and the right
    /// check digits. An id made by a computer has these only by a rare chance.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it holds one.</returns>
    public static bool HasIban(string text)
        => !string.IsNullOrEmpty(text) && FindIbanShapes(text).Any(shape => shape.IsValid);

    // Finds the IBANs to hide. In a row the shape is enough. In groups it can be ordinary text, such as "FY26 2027 2028
    // plan", so it needs the length its country uses, or a word that says it is one. The check digits don't matter here, or
    // one that is mistyped would stay. One can start inside another: it is hidden too when it has its country's length or goes
    // on after the other's end.
    private static List<DigitRun> FindIbans(string text, bool[] leftOut)
    {
        var ibans = new List<DigitRun>();

        foreach (var shape in FindIbanShapes(text))
        {
            var length = 0;
            var digits = 0;

            for (var i = shape.Start; i < shape.End; i++)
            {
                length += char.IsLetterOrDigit(text[i]) ? 1 : 0;
                digits += char.IsDigit(text[i]) && !leftOut[i] ? 1 : 0;
            }

            var iban = new DigitRun(shape.Start, shape.End, digits);

            if (length is >= MinIbanLength and <= MaxIbanLength
                && digits >= InGroupsNearAccountWord
                && (shape.HasLength || ibans.Count == 0 || ibans[^1].End < iban.End)
                && (shape.HasLength || !shape.IsInGroups || FindNearbyWord(text, iban) is NearbyWord.Account or NearbyWord.RightAfterAccount))
            {
                ibans.Add(iban);
            }
        }

        return ibans;
    }

    // Finds what is written like an IBAN. One that turns out to be none can hold the start of a real one, as in
    // "FY26 NL91 ABNA 0417 1643 00".
    private static IEnumerable<IbanShape> FindIbanShapes(string text)
    {
        var match = Iban().Match(text);

        while (match.Success)
        {
            var end = FindIbanEnd(text, match.Index, End(match));
            var hasLength = end > 0;
            var isValid = hasLength && HasIbanCheckDigits(text, match.Index, end);

            yield return new IbanShape(match.Index, hasLength ? end : End(match), hasLength, isValid, match.Groups["by"].Length > 0);

            match = Iban().Match(text, isValid ? end : match.Index + 1);
        }
    }

    // Where the letters and digits are as many as the country uses, since other words can follow in groups of four, or 0
    // when they never are.
    private static int FindIbanEnd(string text, int start, int end)
    {
        if (!_ibanLengths.TryGetValue(text.Substring(start, 2), out var left))
        {
            return 0;
        }

        for (var i = start; i < end; i++)
        {
            if (char.IsAsciiLetterOrDigit(text[i]) && --left == 0)
            {
                return i + 1 == text.Length || !char.IsLetterOrDigit(text[i + 1]) ? i + 1 : 0;
            }
        }

        return 0;
    }

    // The first four characters go last and a letter counts as two digits. What is left after dividing by 97 is 1.
    private static bool HasIbanCheckDigits(string text, int start, int end)
    {
        var left = 0;

        foreach (var character in text.AsSpan(start + 4, end - start - 4))
        {
            left = Add(left, character);
        }

        foreach (var character in text.AsSpan(start, 4))
        {
            left = Add(left, character);
        }

        return left == 1;

        static int Add(int left, char character)
            => char.IsAsciiDigit(character) ? ((left * 10) + character - '0') % 97
                : char.IsAsciiLetter(character) ? ((left * 100) + char.ToUpperInvariant(character) - 'A' + 10) % 97
                : left;
    }

    // The country, two digits and groups of four, with the same character between them or none.
    [GeneratedRegex(@"(?<![\p{L}0-9])[A-Za-z]{2}[0-9]{2}(?<by>[\s\p{Pd}\u2212/._]?)(?:[A-Za-z0-9]{4}\k<by>){2,7}[A-Za-z0-9]{0,4}(?![\p{L}0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex Iban();

    private readonly record struct IbanShape(int Start, int End, bool HasLength, bool IsValid, bool IsInGroups);
}
