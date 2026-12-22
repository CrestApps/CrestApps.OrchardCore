namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Refuses what looks like a bank account or card number where only a reference, a name or the last four digits belong.
/// What it refuses is never repeated in a message or a log.
/// </summary>
internal static class PaymentMethodDetails
{
    private const int AccountNumberDigits = 8;
    private const int GroupedNumberDigits = 12;

    /// <summary>
    /// Gets whether a text can be the reference of a saved payment method: one word with at least one letter that doesn't
    /// hold an account or card number, such as one with a prefix. The ids sites and providers make mix letters and digits,
    /// so a few digits in a row are fine in them.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool IsReference(string value)
        => !string.IsNullOrEmpty(value)
            && value.Length <= PaymentAuthorizationsConstants.MaxMethodReferenceLength
            && !value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            && value.Any(char.IsLetter)
            && !HasNumberOfItsOwn(WithoutGuid(value));

    /// <summary>
    /// Gets whether a text is empty or at most four digits.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsLast4(string value)
        => string.IsNullOrEmpty(value) || (value.Length <= 4 && value.All(char.IsAsciiDigit));

    /// <summary>
    /// Gets whether a text people read holds more digits in a row than the last four of a number.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it may hold an account or card number.</returns>
    public static bool HasLongNumber(string value)
        => LongestRun(value, separators: false) > 4 || LongestRun(value, separators: true) >= 8;

    /// <summary>
    /// Gets whether a free text holds what looks like an account or card number: eight digits in a row, or twelve in
    /// groups. A year, a date written with dashes or a short record number is none.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it may hold one.</returns>
    public static bool HasAccountNumber(string value)
        => LongestRun(value, separators: false) >= AccountNumberDigits || LongestRun(value, separators: true) >= GroupedNumberDigits;

    /// <summary>
    /// Replaces the digits of what <see cref="HasAccountNumber"/> finds, all but the last four, in a name or a title that
    /// can't be refused because whoever asks can't change it. Anything shorter, such as a phone number, stays.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The text to keep.</returns>
    public static string MaskAccountNumber(string value)
    {
        if (!HasAccountNumber(value))
        {
            return value;
        }

        var characters = value.ToCharArray();
        var start = 0;

        while (start < characters.Length)
        {
            var end = start;

            while (end < characters.Length && (char.IsDigit(characters[end]) || IsSeparator(characters[end])))
            {
                end++;
            }

            HideNumber(characters.AsSpan(start, end - start));
            start = end + 1;
        }

        return new string(characters);
    }

    /// <summary>
    /// Replaces the digits of long numbers in a free text, all but the last four, so an account or card number someone
    /// typed there is never kept.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The text to keep.</returns>
    public static string Mask(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var characters = MaskAccountNumber(value).ToCharArray();

        for (var start = 0; start < characters.Length; start++)
        {
            if (!char.IsAsciiDigit(characters[start]))
            {
                continue;
            }

            // A number people write in groups, such as 4242 4242 4242 4242, is one number.
            var end = start;
            var digits = 1;

            for (var i = start + 1; i < characters.Length; i++)
            {
                if (char.IsAsciiDigit(characters[i]))
                {
                    digits++;
                    end = i;
                }
                else if (characters[i] is not (' ' or '-') || !char.IsAsciiDigit(characters[i - 1]))
                {
                    break;
                }
            }

            for (var hide = digits >= 8 ? digits - 4 : 0; hide > 0; start++)
            {
                if (char.IsAsciiDigit(characters[start]))
                {
                    characters[start] = '*';
                    hide--;
                }
            }

            start = end;
        }

        return new string(characters);
    }

    // A GUID at the end can hold many digits in a row by chance, so only what is before it is looked at.
    private static string WithoutGuid(string value)
        => EndsWithGuid(value, 36, "D") ? value[..^36]
            : EndsWithGuid(value, 32, "N") ? value[..^32]
            : value;

    private static bool EndsWithGuid(string value, int length, string format)
        => value.Length >= length
            && Guid.TryParseExact(value.AsSpan(value.Length - length), format, out _)
            && value.AsSpan(value.Length - length).ContainsAnyInRange('A', 'f');

    private static bool HasNumberOfItsOwn(string value)
    {
        if (LongestRun(value, separators: true) >= GroupedNumberDigits)
        {
            return true;
        }

        // A part such as "acct12345678": all its digits are one number.
        var start = 0;

        for (var i = 0; i <= value.Length; i++)
        {
            if (i < value.Length && char.IsLetterOrDigit(value[i]))
            {
                continue;
            }

            var part = value[start..i];
            var run = LongestRun(part, separators: false);

            if (run >= AccountNumberDigits && run == part.Count(char.IsDigit))
            {
                return true;
            }

            start = i + 1;
        }

        return false;
    }

    // Takes digits and what may stand between them. In groups they are one number when there are enough of them; otherwise
    // only a run that is long enough by itself is.
    private static void HideNumber(Span<char> number)
    {
        var digits = 0;

        foreach (var character in number)
        {
            digits += char.IsDigit(character) ? 1 : 0;
        }

        if (digits >= GroupedNumberDigits)
        {
            HideDigits(number, digits - 4);

            return;
        }

        for (var start = 0; start < number.Length; start++)
        {
            var end = start;

            while (end < number.Length && char.IsDigit(number[end]))
            {
                end++;
            }

            if (end - start >= AccountNumberDigits)
            {
                HideDigits(number[start..end], end - start - 4);
            }

            start = end;
        }
    }

    private static void HideDigits(Span<char> number, int count)
    {
        for (var i = 0; count > 0; i++)
        {
            if (char.IsDigit(number[i]))
            {
                number[i] = '*';
                count--;
            }
        }
    }

    private static bool IsSeparator(char character)
        => char.IsWhiteSpace(character) || character is '-' or '.' or '/' or '_';

    private static int LongestRun(string value, bool separators)
    {
        var longest = 0;
        var run = 0;

        foreach (var character in value ?? string.Empty)
        {
            if (char.IsDigit(character))
            {
                longest = Math.Max(longest, ++run);
            }
            else if (!separators || !IsSeparator(character))
            {
                run = 0;
            }
        }

        return longest;
    }
}
