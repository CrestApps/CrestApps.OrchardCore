using System.Globalization;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.SensitiveData;

/// <summary>
/// Finds and masks what looks like a bank account or card number in a text people type, such as a name, a title or a
/// reason: eight digits in a row, or twelve in groups. Dates are left out before the digits are counted, and anything
/// shorter, such as a phone number, stays.
/// </summary>
public static partial class AccountNumberMask
{
    private const int DefaultInARow = 8;
    private const int DefaultInGroups = 12;
    private const int VisibleDigits = 4;

    // A bank account can be shorter, but every card number is longer, so no prefix lets one through.
    private const int MaxRecordNumberDigits = 12;

    // The words before a number that say it is the number to hide. The longer ones also count as a part of a word.
    private static readonly string[] _accountWordParts = ["ACCT", "ACCOUNT", "IBAN", "CARD", "ROUTING", "CHECKING", "SAVINGS", "BANK", "NUMBER"];

    private static readonly HashSet<string> _accountWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ABA", "AC", "ACC", "ACH", "AMEX", "BIC", "BSB", "CC", "CHK", "CREDIT", "DDA", "DEBIT", "DISCOVER", "EFT", "MC", "NO", "NR", "NUM", "PAN", "RTN", "SAV", "SORT", "SWIFT", "VISA",
    };

    /// <summary>
    /// Gets whether a text holds what looks like an account or card number.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="inARow">How many digits in a row are one.</param>
    /// <param name="inGroups">How many digits are one when spaces, dashes, dots, slashes or underscores stand between them.</param>
    /// <returns><see langword="true"/> when it may hold one.</returns>
    public static bool IsFound(string text, int inARow = DefaultInARow, int inGroups = DefaultInGroups)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var leftOut = FindDates(text);
        var row = 0;
        var group = 0;

        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsDigit(text[i]) && !leftOut[i])
            {
                if (++row >= inARow || ++group >= inGroups)
                {
                    return true;
                }

                continue;
            }

            row = 0;

            if (!leftOut[i] && !IsSeparator(text[i]))
            {
                group = 0;
            }
        }

        return false;
    }

    /// <summary>
    /// Replaces the digits of what looks like an account or card number, all but the last four.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text to keep.</returns>
    public static string Apply(string text)
        => string.IsNullOrEmpty(text) ? text : Hide(text, FindDates(text));

    /// <summary>
    /// Does what <see cref="Apply"/> does to the title of a record, and also leaves a record number with its prefix, such
    /// as INV-2026120001 or WO#20261222. A number after a word for an account or a card, one in the shape of an IBAN and
    /// one as long as a card number are masked all the same.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>The title to keep.</returns>
    public static string ApplyToTitle(string title)
    {
        if (string.IsNullOrEmpty(title))
        {
            return title;
        }

        var leftOut = FindDates(title);

        LeaveRecordNumbersOut(title, leftOut);

        return Hide(title, leftOut);
    }

    private static string Hide(string text, bool[] leftOut)
    {
        var characters = text.ToCharArray();
        var start = 0;

        while (start < characters.Length)
        {
            var end = start;
            var digits = 0;

            while (end < characters.Length && (char.IsDigit(characters[end]) || IsSeparator(characters[end])))
            {
                digits += char.IsDigit(characters[end]) && !leftOut[end] ? 1 : 0;
                end++;
            }

            if (digits >= DefaultInGroups)
            {
                HideDigits(characters, leftOut, start, digits - VisibleDigits);
            }
            else
            {
                HideRows(characters, leftOut, start, end);
            }

            start = end + 1;
        }

        return new string(characters);
    }

    // There are too few digits for one number in groups, so only those that are enough in a row are hidden.
    private static void HideRows(char[] characters, bool[] leftOut, int start, int end)
    {
        while (start < end)
        {
            var next = start;

            while (next < end && char.IsDigit(characters[next]) && !leftOut[next])
            {
                next++;
            }

            if (next - start >= DefaultInARow)
            {
                HideDigits(characters, leftOut, start, next - start - VisibleDigits);
            }

            start = next + 1;
        }
    }

    private static void HideDigits(char[] characters, bool[] leftOut, int start, int count)
    {
        for (var i = start; count > 0; i++)
        {
            if (char.IsDigit(characters[i]) && !leftOut[i])
            {
                characters[i] = '*';
                count--;
            }
        }
    }

    // Marks the digits of dates, such as 2026-12-31, 12/31/2026 and 2026-2027. One that a dash or the like ties to more
    // digits is a part of a longer number, unless those are a date too, as in 2026-01-01-2026-12-31.
    private static bool[] FindDates(string text)
    {
        var leftOut = new bool[text.Length];
        var dates = DateCandidate().Matches(text).Where(IsDate).ToList();
        var first = 0;

        while (first < dates.Count)
        {
            var last = first;

            while (last + 1 < dates.Count && dates[last + 1].Index == End(dates[last]) + 1 && Ties(text[End(dates[last])]))
            {
                last++;
            }

            var start = dates[first].Index;
            var end = End(dates[last]);
            var isTied = (start > 1 && Ties(text[start - 1]) && char.IsDigit(text[start - 2]))
                || (end + 1 < text.Length && Ties(text[end]) && char.IsDigit(text[end + 1]));

            for (var i = first; i <= last && !isTied; i++)
            {
                Array.Fill(leftOut, true, dates[i].Index, dates[i].Length);
            }

            first = last + 1;
        }

        return leftOut;
    }

    private static int End(Match match)
        => match.Index + match.Length;

    private static bool IsDate(Match match)
    {
        var year = Number(match, "year");

        if (match.Groups["until"].Success)
        {
            return IsYear(year) && IsYear(Number(match, "until")) && Number(match, "until") >= year;
        }

        if (match.Groups["month"].Success)
        {
            return IsYear(year) && IsDayOfMonth(Number(match, "month"), Number(match, "day"));
        }

        // The month comes first in some countries and the day in others.
        var one = Number(match, "one");
        var other = Number(match, "other");

        return (match.Groups["year"].Length == 2 || IsYear(year)) && (IsDayOfMonth(one, other) || IsDayOfMonth(other, one));
    }

    private static int Number(Match match, string group)
        => int.Parse(match.Groups[group].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    private static bool IsYear(int year)
        => year is >= 1900 and < 2100;

    private static bool IsDayOfMonth(int month, int day)
        => month is >= 1 and <= 12 && day is >= 1 and <= 31;

    // Marks the digits after a prefix of letters and a dash or a number sign.
    private static void LeaveRecordNumbersOut(string title, bool[] leftOut)
    {
        for (var i = 2; i < title.Length; i++)
        {
            if (!char.IsDigit(title[i])
                || !(IsDash(title[i - 1]) || title[i - 1] == '#')
                || !char.IsLetter(title[i - 2])
                || !IsRecordPrefix(title, i - 1)
                || CountRecordNumberDigits(title, i, leftOut) > MaxRecordNumberDigits)
            {
                continue;
            }

            while (i < title.Length && (char.IsDigit(title[i]) || (IsDash(title[i]) && i + 1 < title.Length && char.IsDigit(title[i + 1]))))
            {
                leftOut[i++] = true;
            }
        }
    }

    private static bool IsRecordPrefix(string title, int end)
    {
        var start = end;

        while (start > 0 && (char.IsLetter(title[start - 1]) || IsDash(title[start - 1]) || title[start - 1] is '#' or '_'))
        {
            start--;
        }

        // Digits before the letters are the shape of an IBAN, such as NL91-ABNA-0417 or NL91 ABNA-0417.
        var before = start;

        while (before > 0 && IsSeparator(title[before - 1]))
        {
            before--;
        }

        if ((before == start && before > 0 && char.IsDigit(title[before - 1])) || EndsWithIbanStart(title.AsSpan(0, before)))
        {
            return false;
        }

        foreach (var word in Words().EnumerateMatches(title.AsSpan(start, end - start)))
        {
            var letters = title.Substring(start + word.Index, word.Length);

            if (_accountWords.Contains(letters) || _accountWordParts.Any(part => letters.Contains(part, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        return true;
    }

    // Two letters for the country and two digits.
    private static bool EndsWithIbanStart(ReadOnlySpan<char> text)
        => text.Length >= 4
            && char.IsDigit(text[^1])
            && char.IsDigit(text[^2])
            && char.IsLetter(text[^3])
            && char.IsLetter(text[^4])
            && (text.Length == 4 || !char.IsLetterOrDigit(text[^5]));

    // Counts all digits up to the next letter, so the start of a card number written in groups is no record number. A day
    // in front, as in INV-20261222-000123, isn't counted.
    private static int CountRecordNumberDigits(string title, int start, bool[] leftOut)
    {
        var digits = 0;
        var end = start;

        for (; end < title.Length && (char.IsDigit(title[end]) || IsSeparator(title[end])); end++)
        {
            digits += char.IsDigit(title[end]) && !leftOut[end] ? 1 : 0;
        }

        return start + 8 < end && !char.IsDigit(title[start + 8]) && IsCompactDate(title.AsSpan(start, 8)) ? digits - 8 : digits;
    }

    private static bool IsCompactDate(ReadOnlySpan<char> text)
        => DateOnly.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && IsYear(date.Year);

    // What can stand between the digits of one number, invisible characters included.
    private static bool IsSeparator(char character)
        => char.IsWhiteSpace(character)
            || IsDash(character)
            || character is '.' or '/' or '_'
            || char.GetUnicodeCategory(character) == UnicodeCategory.Format;

    private static bool Ties(char character)
        => IsSeparator(character) && !char.IsWhiteSpace(character);

    // Every dash, such as the en dash and the hyphen that doesn't break, and the minus sign.
    private static bool IsDash(char character)
        => char.GetUnicodeCategory(character) == UnicodeCategory.DashPunctuation || character == '\u2212';

    // A year of two digits only with slashes or dots: with dashes it is how a sort code is written.
    [GeneratedRegex(@"(?<!\d)(?:(?<year>[0-9]{4})(?<by>[\p{Pd}\u2212/._])(?<month>[0-9]{1,2})\k<by>(?<day>[0-9]{1,2})|(?<one>[0-9]{1,2})(?<by>[\p{Pd}\u2212/._])(?<other>[0-9]{1,2})\k<by>(?<year>[0-9]{4})|(?<one>[0-9]{1,2})(?<by>[/.])(?<other>[0-9]{1,2})\k<by>(?<year>[0-9]{2})|(?<year>[0-9]{4})[\p{Pd}\u2212/](?<until>[0-9]{4}))(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex DateCandidate();

    [GeneratedRegex(@"\p{L}+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();
}
