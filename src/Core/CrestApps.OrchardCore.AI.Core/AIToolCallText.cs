using CrestApps.OrchardCore.Currencies;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Writes the amounts and the lists of names in the sentence of an approval card (see
/// <see cref="Calls.IAIToolCallDescriber"/>), so every tool's card shows them the same way.
/// </summary>
public static class AIToolCallText
{
    /// <summary>
    /// How many names a list shows before it is cut. The sentence has room for 500 characters.
    /// </summary>
    public const int MaxNames = 5;

    /// <summary>
    /// Formats an amount with its currency.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="currency">The currency.</param>
    /// <returns>The amount, such as <c>120.00 USD</c>.</returns>
    public static string Money(decimal amount, string currency)
        => $"{CurrencyScale.Format(amount, currency)} {currency}";

    /// <summary>
    /// Lists names, each once. After <see cref="MaxNames"/> of them the list ends with an ellipsis, so give the count too.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <returns>The names, such as <c>Dana Reed, Omar Haddad</c>.</returns>
    public static string Names(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);

        var known = names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.Ordinal).ToArray();

        return string.Concat(string.Join(", ", known.Take(MaxNames)), known.Length > MaxNames ? ", …" : null);
    }
}
