using System.Text;
using CrestApps.OrchardCore.Numbering;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// Member card numbers: <see cref="MembershipsConstants.CardNumberLength"/> characters of <see cref="ReadableCodes"/>,
/// shown in groups of five and read back whatever the case, spaces or dashes.
/// </summary>
public static class MembershipCards
{
    /// <summary>
    /// Returns a new random card number.
    /// </summary>
    public static string Generate()
        => ReadableCodes.Generate(MembershipsConstants.CardNumberLength);

    /// <summary>
    /// Reads a card number as typed or scanned: upper case, without spaces or dashes. Returns <see langword="null"/>
    /// when what's left isn't a card number.
    /// </summary>
    /// <param name="value">What was typed or scanned.</param>
    public static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            if (character is ' ' or '-' or '\t')
            {
                continue;
            }

            var upper = char.ToUpperInvariant(character);

            if (!ReadableCodes.Alphabet.Contains(upper, StringComparison.Ordinal))
            {
                return null;
            }

            builder.Append(upper);
        }

        return builder.Length == MembershipsConstants.CardNumberLength ? builder.ToString() : null;
    }

    /// <summary>
    /// Formats a card number to read out, in groups of five.
    /// </summary>
    public static string Format(string cardNumber)
    {
        if (string.IsNullOrEmpty(cardNumber) || cardNumber.Length <= 5)
        {
            return cardNumber;
        }

        var builder = new StringBuilder(cardNumber.Length + (cardNumber.Length / 5));

        for (var index = 0; index < cardNumber.Length; index++)
        {
            if (index > 0 && index % 5 == 0)
            {
                builder.Append(' ');
            }

            builder.Append(cardNumber[index]);
        }

        return builder.ToString();
    }
}
