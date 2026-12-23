using CrestApps.OrchardCore.SensitiveData;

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
    /// hold an account or card number or an IBAN, such as one with a prefix. The ids sites and providers make mix letters and digits,
    /// so a few digits in a row are fine in them.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool IsReference(string value)
        => !string.IsNullOrEmpty(value)
            && value.Length <= PaymentAuthorizationsConstants.MaxMethodReferenceLength
            && !value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            && value.Any(char.IsLetter)
            && !AccountNumberMask.HasIban(value)
            && !HasNumberOfItsOwn(WithoutGuid(value));

    /// <summary>
    /// Gets whether a text is empty or at most four digits.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsLast4(string value)
        => string.IsNullOrEmpty(value) || (value.Length <= 4 && value.All(char.IsAsciiDigit));

    /// <summary>
    /// Gets whether a name holds more digits in a row than the last four of a number. A date is none.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it may hold an account or card number.</returns>
    public static bool HasLongNumber(string value)
        => AccountNumberMask.HasDigits(value, inARow: 5, inGroups: 8);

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
        if (AccountNumberMask.HasDigits(value, inARow: GroupedNumberDigits, inGroups: GroupedNumberDigits))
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
            var run = LongestRun(part);

            if (run >= AccountNumberDigits && run == part.Count(char.IsDigit))
            {
                return true;
            }

            start = i + 1;
        }

        return false;
    }

    private static int LongestRun(string value)
    {
        var longest = 0;
        var run = 0;

        foreach (var character in value)
        {
            run = char.IsDigit(character) ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return longest;
    }
}
