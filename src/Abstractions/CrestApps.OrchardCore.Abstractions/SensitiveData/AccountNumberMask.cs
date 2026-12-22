using System.Globalization;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.SensitiveData;

/// <summary>
/// Finds and masks what looks like a bank account or card number in a text people type, such as a name, a title or a
/// reason: eight digits in a row, twelve in groups, fewer in groups near a word for an account or a card, or an IBAN. Dates are
/// left out before the digits are counted. A phone number written in groups stays, and so does one in a row with a plus sign
/// and its country code, up to thirteen digits when they aren't a valid card number, unless a word for an account is near.
/// One of eight digits or more in a row without the plus sign can't be told from an account number and is masked.
/// </summary>
public static partial class AccountNumberMask
{
    private const int DefaultInARow = 8;
    private const int DefaultInGroups = 12;
    private const int VisibleDigits = 4;

    // How many digits in groups are an account number near a word for one, and right behind it.
    private const int InGroupsNearAccountWord = 8;
    private const int InGroupsAfterAccountWord = 5;

    // How far from the digits a word still says what they are.
    private const int MaxWordsAway = 5;
    private const int MaxCharactersAway = 80;
    private const int MaxFillerWordLength = 7;

    // The digits of a phone number with its country code. A longer one than the first must be in groups, like a phone number.
    private const int MaxPhoneDigitsInARow = 13;
    private const int MaxPhoneDigits = 15;
    private const int MaxPhoneGroupDigits = 7;
    private const int MinCardDigits = 13;

    // How much of a text that is too long is read past its end: a number at the end and the words that say what it is.
    private const int ReadPastEnd = 200;

    // A bank account can be shorter, but every card number is longer, so no prefix lets one through.
    private const int MaxRecordNumberDigits = 12;

    // The words before a number that say it is the number to hide. The longer ones also count as a part of a word.
    private static readonly string[] _accountWordParts = ["ACCT", "ACCOUNT", "IBAN", "CARD", "ROUTING", "CHECKING", "SAVINGS", "BANK", "NUMBER"];

    private static readonly HashSet<string> _accountWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ABA", "AC", "ACC", "ACH", "AMEX", "BIC", "BSB", "CC", "CHK", "CREDIT", "DDA", "DEBIT", "DISCOVER", "EFT", "MC", "NO", "NR", "NUM", "PAN", "RTN", "SAV", "SORT", "SWIFT", "VISA",
    };

    // The same in a sentence, where fewer words are clear enough: "no" and "number" are said of anything.
    private static readonly HashSet<string> _accountWordsInText = new(StringComparer.OrdinalIgnoreCase)
    {
        "ABA", "AC", "ACC", "ACCOUNT", "ACCOUNTS", "ACCT", "ACCTS", "ACH", "AMEX", "BANK", "BANKACCOUNT", "BSB", "CARD", "CARDS", "CHECKING", "CREDIT", "DDA", "DEBIT", "IBAN", "MASTERCARD", "PAN", "ROUTING", "RTN", "SAVINGS", "SORT", "VISA",
    };

    // An amount is debited or credited, so a few digits right behind these are one.
    private static readonly HashSet<string> _amountWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "CREDIT", "DEBIT",
    };

    private static readonly HashSet<string> _phoneWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "CALL", "CELL", "CONTACT", "DIAL", "FAX", "MOBILE", "PHONE", "REACH", "RING", "SMS", "TEL", "TELEPHONE", "TEXT", "WHATSAPP",
    };

    // What can stand between a word for an account and its number.
    private static readonly HashSet<string> _fillerWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "CODE", "IS", "NO", "NR", "NUM", "NUMBER", "NUMBERS",
    };

    // The words that number a record, the prefixes our own modules give their numbers included. Any other word may be the
    // name of a bank, so it lets no number through. One letter counts only by itself, not as in N/A-12345678.
    private static readonly HashSet<string> _recordPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "A", "AGR", "AGREEMENT", "BILL", "BOOKING", "CASE", "CERT", "CN", "CONTRACT", "CTR", "DOC", "EST", "ESTIMATE", "INV", "INVOICE", "JOB", "ORD", "ORDER", "PO", "PRJ", "PROJ", "PROJECT", "QTE", "QUO", "QUOTE", "R", "REQ", "RF", "RMA", "SA", "SO", "SUB", "T", "TICKET", "TKT", "V", "WO",
    };

    private enum NearbyWord
    {
        None,
        Account,
        RightAfterAccount,
        Other,
    }

    /// <summary>
    /// Gets whether a text holds what looks like an account or card number: what <see cref="Apply(string)"/> would mask.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it may hold one.</returns>
    public static bool IsFound(string text)
        => !string.IsNullOrEmpty(text) && Find(text, FindDates(text)).Any();

    /// <summary>
    /// Gets whether a text holds at least so many digits, dates left out, for a field that needs no number at all, such as
    /// the name of a payment method. A phone number counts too.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="inARow">How many digits in a row are too many.</param>
    /// <param name="inGroups">How many digits are too many when spaces, dashes, dots, slashes or underscores stand between them.</param>
    /// <returns><see langword="true"/> when it holds that many.</returns>
    public static bool HasDigits(string text, int inARow, int inGroups)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var leftOut = FindDates(text);

        return FindRuns(text, leftOut).Any(run => run.Digits >= inGroups || FindRows(text, leftOut, run, inARow).Any());
    }

    /// <summary>
    /// Replaces the digits of what looks like an account or card number, all but the last four.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text to keep.</returns>
    public static string Apply(string text)
        => string.IsNullOrEmpty(text) ? text : Hide(text, FindDates(text));

    /// <summary>
    /// Does what <see cref="Apply(string)"/> does to a text of which only the start is kept. The rest isn't read, so a very
    /// long text takes no longer, and a number at the end is masked as a whole before it is cut.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">How many characters are kept.</param>
    /// <returns>The text to keep.</returns>
    public static string Apply(string text, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLength);

        if (text is null || text.Length <= maxLength)
        {
            return Apply(text);
        }

        return Apply(text[..Math.Min(text.Length, maxLength + ReadPastEnd)])[..maxLength];
    }

    /// <summary>
    /// Does what <see cref="Apply(string)"/> does to the title of a record, and also leaves a record number with its prefix, such
    /// as INV-2026120001 or WO#20261222. Only the usual words for a record let a number through. One after a word for an
    /// account or a card, one in the shape of an IBAN and one as long as a card number are masked all the same.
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

        foreach (var number in Find(text, leftOut))
        {
            var count = number.Digits - Math.Max(0, VisibleDigits - CountDigitsAfterComma(text, number.End));

            for (var i = number.Start; count > 0 && i < number.End; i++)
            {
                if (char.IsDigit(characters[i]) && !leftOut[i])
                {
                    characters[i] = '*';
                    count--;
                }
            }
        }

        return new string(characters);
    }

    // Digits right after a comma belong to the number before it, so they are its last ones.
    private static int CountDigitsAfterComma(string text, int end)
    {
        if (end >= text.Length || text[end] != ',')
        {
            return 0;
        }

        var next = end + 1;

        while (next < text.Length && char.IsDigit(text[next]))
        {
            next++;
        }

        return next - end - 1;
    }

    // Finds the numbers to hide.
    private static IEnumerable<DigitRun> Find(string text, bool[] leftOut)
    {
        var ibans = FindIbans(text, leftOut);
        var next = 0;

        foreach (var iban in ibans)
        {
            yield return iban;
        }

        foreach (var run in FindRuns(text, leftOut))
        {
            // Both are in the order of the text, so each is passed once.
            while (next < ibans.Count && ibans[next].End <= run.Start)
            {
                next++;
            }

            if (next < ibans.Count && ibans[next].Start <= run.Start && run.End <= ibans[next].End)
            {
                continue;
            }

            // Nothing is hidden of fewer digits, whatever stands near them.
            if (run.Digits <= VisibleDigits)
            {
                continue;
            }

            var word = FindNearbyWord(text, run);

            if (word is not (NearbyWord.Account or NearbyWord.RightAfterAccount) && IsInternationalPhoneNumber(text, leftOut, run))
            {
                continue;
            }

            if (run.Digits >= DefaultInGroups
                || (word is NearbyWord.Account or NearbyWord.RightAfterAccount && run.Digits >= InGroupsNearAccountWord)
                || (word == NearbyWord.RightAfterAccount && run.Digits >= InGroupsAfterAccountWord && !IsAmount(text, run)))
            {
                yield return run;

                continue;
            }

            // There are too few digits for one number in groups, so only those that are enough in a row are hidden.
            foreach (var row in FindRows(text, leftOut, run, DefaultInARow))
            {
                yield return row;
            }
        }
    }

    // Finds the digits with only separators between them. Those left out don't count, and don't end a run either.
    private static IEnumerable<DigitRun> FindRuns(string text, bool[] leftOut)
    {
        var start = 0;

        while (start < text.Length)
        {
            var end = start;
            var digits = 0;

            while (end < text.Length && (char.IsDigit(text[end]) || IsSeparator(text[end])))
            {
                digits += char.IsDigit(text[end]) && !leftOut[end] ? 1 : 0;
                end++;
            }

            if (digits > 0)
            {
                // Without the separators around it: a full stop after a number ends the sentence.
                var first = start;
                var last = end;

                while (!char.IsDigit(text[first]))
                {
                    first++;
                }

                while (!char.IsDigit(text[last - 1]))
                {
                    last--;
                }

                yield return new DigitRun(first, last, digits);
            }

            start = end + 1;
        }
    }

    private static IEnumerable<DigitRun> FindRows(string text, bool[] leftOut, DigitRun run, int length)
    {
        var start = run.Start;

        while (start < run.End)
        {
            var end = start;

            while (end < run.End && char.IsDigit(text[end]) && !leftOut[end])
            {
                end++;
            }

            if (end - start >= length)
            {
                yield return new DigitRun(start, end, end - start);
            }

            start = end + 1;
        }
    }

    // The nearest word before the digits that says what they are, or the nearest one after them when none before does.
    private static NearbyWord FindNearbyWord(string text, DigitRun run)
    {
        var isRightAfter = true;
        var words = 0;
        var at = run.Start;

        while (at > 0 && words < MaxWordsAway && run.Start - at < MaxCharactersAway)
        {
            var character = text[at - 1];

            if (!char.IsLetter(character))
            {
                if (EndsSentence(text, at - 1))
                {
                    break;
                }

                isRightAfter = isRightAfter && (IsSeparator(character) || character is ':' or '#' or '(');
                at--;

                continue;
            }

            var start = at - 1;

            while (start > 0 && char.IsLetter(text[start - 1]))
            {
                start--;
            }

            var word = text[start..at];

            if (_accountWordsInText.Contains(word) || IsAccountAbbreviation(text, start, at))
            {
                var isAmount = words == 0 && _amountWords.Contains(word) && IsOneRow(text, run);

                return isRightAfter && !isAmount ? NearbyWord.RightAfterAccount : NearbyWord.Account;
            }

            if (_phoneWords.Contains(word) || (words == 0 && word.Length > 1 && IsJoined(text, at, run.Start) && _recordPrefixes.Contains(word)))
            {
                return NearbyWord.Other;
            }

            isRightAfter = isRightAfter && _fillerWords.Contains(word);
            words++;
            at = start;
        }

        words = 0;
        at = run.End;

        while (at < text.Length && words < MaxWordsAway && at - run.End < MaxCharactersAway)
        {
            if (!char.IsLetter(text[at]))
            {
                if (text[at] == ',' || EndsSentence(text, at))
                {
                    break;
                }

                at++;

                continue;
            }

            var end = at + 1;

            while (end < text.Length && char.IsLetter(text[end]))
            {
                end++;
            }

            var word = text[at..end];

            if (_accountWordsInText.Contains(word) || (end + 1 < text.Length && IsAccountAbbreviation(text, end + 1, end + 2)))
            {
                return NearbyWord.Account;
            }

            if (_phoneWords.Contains(word))
            {
                return NearbyWord.Other;
            }

            words++;
            at = end;
        }

        return NearbyWord.None;
    }

    // A prefix has a dash or a number sign between it and its number, as in SA-00012. With a space, it may be the end of the
    // name of a bank.
    private static bool IsJoined(string text, int end, int start)
        => end == start - 1 && (IsDash(text[end]) || text[end] == '#');

    // "A/C", of which the C stands at the start.
    private static bool IsAccountAbbreviation(string text, int start, int end)
        => end - start == 1
            && text[start] is 'C' or 'c'
            && start >= 2
            && text[start - 1] == '/'
            && text[start - 2] is 'A' or 'a'
            && (start == 2 || !char.IsLetter(text[start - 3]))
            && (end == text.Length || !char.IsLetter(text[end]));

    // A dot after a short word is an abbreviation, as in "Acct. no. 1234", and the number still follows in
    // "Account number. 1234".
    private static bool EndsSentence(string text, int index)
    {
        if (text[index] is '!' or '?' or ';')
        {
            return true;
        }

        if (text[index] != '.' || (index + 1 < text.Length && !char.IsWhiteSpace(text[index + 1])))
        {
            return false;
        }

        var start = index;

        while (start > 0 && index - start <= MaxFillerWordLength && char.IsLetter(text[start - 1]))
        {
            start--;
        }

        return index - start is 0 or > 4 && !_fillerWords.Contains(text[start..index]);
    }

    private static bool IsOneRow(string text, DigitRun run)
        => !text.AsSpan(run.Start, run.End - run.Start).ContainsAnyExceptInRange('0', '9');

    // A plus sign and the digits of a country code and a phone number. A number as long as a card's that also has its
    // check digit is taken for a card.
    private static bool IsInternationalPhoneNumber(string text, bool[] leftOut, DigitRun run)
        => run.Start > 0
            && text[run.Start - 1] == '+'
            && (run.Start == 1 || !char.IsLetterOrDigit(text[run.Start - 2]))
            && run.Digits is >= DefaultInARow and <= MaxPhoneDigits
            && CountDigitsAfterComma(text, run.End) == 0
            && (run.Digits <= MaxPhoneDigitsInARow || IsGroupedLikePhoneNumber(text, leftOut, run))
            && (run.Digits < MinCardDigits || !HasCardCheckDigit(text, leftOut, run));

    // A country code of up to three digits and at least two short groups. A card starts with four.
    private static bool IsGroupedLikePhoneNumber(string text, bool[] leftOut, DigitRun run)
    {
        var groups = 0;
        var i = run.Start;

        while (i < run.End)
        {
            var start = i;

            while (i < run.End && char.IsDigit(text[i]) && !leftOut[i])
            {
                i++;
            }

            if (i > start && i - start > (groups++ == 0 ? 3 : MaxPhoneGroupDigits))
            {
                return false;
            }

            i++;
        }

        return groups >= 3;
    }

    private static bool HasCardCheckDigit(string text, bool[] leftOut, DigitRun run)
    {
        var sum = 0;
        var isDoubled = false;

        for (var i = run.End - 1; i >= run.Start; i--)
        {
            if (!char.IsDigit(text[i]) || leftOut[i])
            {
                continue;
            }

            var digit = (int)char.GetNumericValue(text[i]) * (isDoubled ? 2 : 1);
            sum += digit > 9 ? digit - 9 : digit;
            isDoubled = !isDoubled;
        }

        return sum % 10 == 0;
    }

    // An amount such as 1500.00.
    private static bool IsAmount(string text, DigitRun run)
        => Amount().IsMatch(text.AsSpan(run.Start, run.End - run.Start));

    // Marks the digits of dates, such as 2026-12-31, 12/31/2026 and 2026-2027. One that a dash or the like ties to more
    // digits is a part of a longer number, unless those are a date too, as in 2026-01-01-2026-12-31. A month, such as
    // 12/2026, and years with spaces between them, such as 2026 - 2027, look less like a date: other digits beside them,
    // with a space or the like between, are enough to count them.
    private static bool[] FindDates(string text)
    {
        var leftOut = new bool[text.Length];
        var all = DateCandidate().Matches(text).Where(IsDate).ToList();
        var dates = all.Where(date => !IsShortDate(date)).ToList();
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

        LeaveShortDatesOut(text, all, leftOut);

        return leftOut;
    }

    private static void LeaveShortDatesOut(string text, List<Match> dates, bool[] leftOut)
    {
        var first = 0;

        while (first < dates.Count)
        {
            var last = first;

            while (last + 1 < dates.Count && SkipSeparators(text, End(dates[last])) == dates[last + 1].Index)
            {
                last++;
            }

            var before = dates[first].Index;

            while (before > 0 && IsSeparator(text[before - 1]))
            {
                before--;
            }

            var after = SkipSeparators(text, End(dates[last]));

            if ((before == 0 || !char.IsDigit(text[before - 1])) && (after == text.Length || !char.IsDigit(text[after])))
            {
                foreach (var date in dates[first..(last + 1)].Where(IsShortDate))
                {
                    Array.Fill(leftOut, true, date.Index, date.Length);
                }
            }

            first = last + 1;
        }
    }

    private static int SkipSeparators(string text, int start)
    {
        while (start < text.Length && IsSeparator(text[start]))
        {
            start++;
        }

        return start;
    }

    private static bool IsShortDate(Match date)
        => date.Groups["until"].Success
            ? date.ValueSpan.ContainsAny(' ', '\t', '\u00A0')
            : !date.Groups["day"].Success && !date.Groups["other"].Success;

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
            return IsYear(year) && IsDayOfMonth(Number(match, "month"), match.Groups["day"].Success ? Number(match, "day") : 1);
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

    // Marks the digits after a prefix of letters and a dash or a number sign, and the dates right behind them, such as the
    // name of the agreement in "SA-00012 2026 - 2027".
    private static void LeaveRecordNumbersOut(string title, bool[] leftOut)
    {
        var dates = new bool[title.Length];

        foreach (var date in DateCandidate().Matches(title).Where(IsDate))
        {
            Array.Fill(dates, true, date.Index, date.Length);
        }

        for (var i = 2; i < title.Length; i++)
        {
            if (!char.IsDigit(title[i])
                || !(IsDash(title[i - 1]) || title[i - 1] == '#')
                || !char.IsLetter(title[i - 2])
                || !IsRecordPrefix(title, i - 1))
            {
                continue;
            }

            var end = i;

            while (end < title.Length && (char.IsDigit(title[end]) || (IsDash(title[end]) && end + 1 < title.Length && char.IsDigit(title[end + 1]))))
            {
                end++;
            }

            // All digits up to the next letter count, so the start of a card number written in groups is no record number,
            // unless only dates follow. One that starts in the number itself is a part of it.
            var last = end;
            var isDated = end == title.Length || !dates[end - 1] || !dates[end];

            for (; last < title.Length && (char.IsDigit(title[last]) || IsSeparator(title[last])); last++)
            {
                isDated = isDated && (!char.IsDigit(title[last]) || dates[last]);
            }

            if (CountRecordNumberDigits(title, i, isDated ? end : last, leftOut) > MaxRecordNumberDigits)
            {
                continue;
            }

            Array.Fill(leftOut, true, i, (isDated ? last : end) - i);
            i = end;
        }
    }

    private static bool IsRecordPrefix(string title, int end)
    {
        var start = end;

        while (start > 0
            && (char.IsLetter(title[start - 1])
                || IsDash(title[start - 1])
                || title[start - 1] is '#' or '_'
                || (title[start - 1] == '/' && start > 1 && char.IsLetter(title[start - 2]))))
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

        var isRecord = false;
        var words = 0;

        foreach (var word in Words().EnumerateMatches(title.AsSpan(start, end - start)))
        {
            var letters = title.Substring(start + word.Index, word.Length);

            if (_accountWords.Contains(letters)
                || IsAccountAbbreviation(title, start + word.Index, start + word.Index + word.Length)
                || _accountWordParts.Any(part => letters.Contains(part, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            // The last word counts, as in CONTOSO-INV-2026120001.
            isRecord = _recordPrefixes.Contains(letters) && (letters.Length > 1 || words == 0);
            words++;
        }

        return isRecord;
    }

    // Two letters for the country and two digits.
    private static bool EndsWithIbanStart(ReadOnlySpan<char> text)
        => text.Length >= 4
            && char.IsDigit(text[^1])
            && char.IsDigit(text[^2])
            && char.IsLetter(text[^3])
            && char.IsLetter(text[^4])
            && (text.Length == 4 || !char.IsLetterOrDigit(text[^5]));

    // A day in front, as in INV-20261222-000123, isn't counted.
    private static int CountRecordNumberDigits(string title, int start, int end, bool[] leftOut)
    {
        var digits = 0;

        for (var i = start; i < end; i++)
        {
            digits += char.IsDigit(title[i]) && !leftOut[i] ? 1 : 0;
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
    [GeneratedRegex(@"(?<!\d)(?:(?<year>[0-9]{4})(?<by>[\p{Pd}\u2212/._])(?<month>[0-9]{1,2})\k<by>(?<day>[0-9]{1,2})|(?<one>[0-9]{1,2})(?<by>[\p{Pd}\u2212/._])(?<other>[0-9]{1,2})\k<by>(?<year>[0-9]{4})|(?<one>[0-9]{1,2})(?<by>[/.])(?<other>[0-9]{1,2})\k<by>(?<year>[0-9]{2})|(?<year>[0-9]{4})[ \t\u00A0]?[\p{Pd}\u2212/][ \t\u00A0]?(?<until>[0-9]{4})(?![\p{Pd}\u2212/._]?\d)|(?<month>[0-9]{1,2})[\p{Pd}\u2212/.](?<year>[0-9]{4})|(?<year>[0-9]{4})[\p{Pd}\u2212/.](?<month>[0-9]{1,2}))(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex DateCandidate();

    [GeneratedRegex(@"\p{L}+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    [GeneratedRegex(@"^[0-9]+\.[0-9]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex Amount();

    private readonly record struct DigitRun(int Start, int End, int Digits);
}
