namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Refuses what looks like a bank account or card number where only a reference, a name or the last four digits belong.
/// What it refuses is never repeated in a message or a log.
/// </summary>
internal static class PaymentMethodDetails
{
    /// <summary>
    /// Gets whether a text can be the reference of a saved payment method: one word with at least one letter that isn't a
    /// card number with something around it.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool IsReference(string value)
        => !string.IsNullOrEmpty(value)
            && value.Length <= PaymentAuthorizationsConstants.MaxMethodReferenceLength
            && !value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            && value.Any(char.IsLetter)
            && !HasCardNumber(value);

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

        var characters = value.ToCharArray();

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

    private static bool HasCardNumber(string value)
    {
        var start = -1;

        for (var i = 0; i <= value.Length; i++)
        {
            if (i < value.Length && char.IsAsciiDigit(value[i]))
            {
                start = start < 0 ? i : start;

                continue;
            }

            if (start >= 0 && i - start is >= 13 and <= 19 && PassesLuhn(value.AsSpan(start, i - start)))
            {
                return true;
            }

            start = -1;
        }

        return false;
    }

    private static int LongestRun(string value, bool separators)
    {
        var longest = 0;
        var run = 0;

        foreach (var character in value ?? string.Empty)
        {
            if (char.IsAsciiDigit(character))
            {
                longest = Math.Max(longest, ++run);
            }
            else if (!separators || character is not (' ' or '-' or '.'))
            {
                run = 0;
            }
        }

        return longest;
    }

    private static bool PassesLuhn(ReadOnlySpan<char> digits)
    {
        var sum = 0;

        for (var i = 0; i < digits.Length; i++)
        {
            var digit = digits[digits.Length - 1 - i] - '0';

            if (i % 2 == 1)
            {
                digit = digit > 4 ? (digit * 2) - 9 : digit * 2;
            }

            sum += digit;
        }

        return sum % 10 == 0;
    }
}
