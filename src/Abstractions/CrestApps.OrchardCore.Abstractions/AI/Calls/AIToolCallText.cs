using System.Globalization;
using System.Text;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Currencies;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Calls;

/// <summary>
/// Writes the amounts and the lists of names in the sentence of an approval card (see
/// <see cref="IAIToolCallDescriber"/>), so every tool's card shows them the same way.
/// </summary>
public static class AIToolCallText
{
    /// <summary>
    /// How many names a list shows before it is cut. The sentence has room for 500 characters.
    /// </summary>
    public const int MaxNames = 5;

    // An item cut shorter than this no longer says which record it is.
    private const int MinItemLength = 16;

    // How long an item may be when there are too many to name them all anyway.
    private const int MaxItemLength = 48;

    /// <summary>
    /// Formats an amount as the site's pages do, followed by the code of its currency: the person who approves a payment
    /// has to see which dollars are meant.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="currency">The currency.</param>
    /// <returns>The amount, such as <c>$1,284.00 USD</c>.</returns>
    public static string Money(decimal amount, string currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            return CurrencyScale.FormatForDisplay(amount, currency, CultureInfo.CurrentCulture);
        }

        var code = currency.Trim().ToUpperInvariant();
        var hasSymbol = !string.Equals(CurrencyFormat.GetSymbol(code).Trim(), code, StringComparison.OrdinalIgnoreCase);

        return $"{(hasSymbol ? CurrencyFormat.WithSymbol(amount, code) : CurrencyScale.FormatForDisplay(amount, code, CultureInfo.CurrentCulture))} {code}";
    }

    /// <summary>
    /// Writes a date and time in the time zone of the person who reads it.
    /// </summary>
    /// <param name="localClock">The clock of the user or the site.</param>
    /// <param name="utc">The time, in UTC.</param>
    /// <returns>The local date and time.</returns>
    public static async Task<string> LocalTimeAsync(ILocalClock localClock, DateTime utc)
    {
        ArgumentNullException.ThrowIfNull(localClock);

        return (await localClock.ConvertToLocalAsync(DateTime.SpecifyKind(utc, DateTimeKind.Utc))).DateTime.ToString("g", CultureInfo.CurrentCulture);
    }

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

    /// <summary>
    /// Adds the records a call is about to the sentence that sums it up (see
    /// <see cref="WithItems(string, IEnumerable{ValueTuple{string, string}})"/>).
    /// </summary>
    /// <param name="sentence">The sentence, such as <c>E-mail 3 reminders</c>.</param>
    /// <param name="items">What to say about each record.</param>
    /// <returns>The sentence and the list.</returns>
    public static string WithItems(string sentence, IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        return WithItems(sentence, items.Select(item => (item, (string)null)));
    }

    /// <summary>
    /// Adds the records a call is about to the sentence that sums it up, one after the other. When they don't
    /// all fit on the card, the text of each is cut to an equal part of the room, so that a long one never hides the
    /// others. When there are too many for that, the last are left out and the list ends with an ellipsis, so the sentence has
    /// to say how many there are.
    /// </summary>
    /// <param name="sentence">The sentence, such as <c>E-mail 3 reminders</c>.</param>
    /// <param name="items">What to say about each record: a text that may be cut, and what is never cut, such as its amount.</param>
    /// <returns>The sentence and the list.</returns>
    public static string WithItems(string sentence, IEnumerable<(string Text, string Amount)> items)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(items);

        const string separator = " • ";
        const string more = " …";

        var lines = items.Select(item => (item.Text, Amount: string.IsNullOrEmpty(item.Amount) ? string.Empty : ", " + item.Amount)).ToArray();
        var text = new StringBuilder(sentence);
        var room = ToolApprovalRequests.MaxSummaryLength - sentence.Length;

        // Every item is named before any is told in full: when they don't fit, each is cut to an equal part of the room.
        var longest = int.MaxValue;

        if (lines.Sum(line => separator.Length + line.Text.Length + line.Amount.Length) > room)
        {
            var part = ((room - more.Length) / lines.Length) - separator.Length;

            longest = part - lines.Max(line => line.Amount.Length) >= MinItemLength ? part : MaxItemLength;
        }

        foreach (var (name, amount) in lines)
        {
            var item = (longest == int.MaxValue ? name : Cut(name, Math.Max(MinItemLength, longest - amount.Length))) + amount;

            if (text.Length + separator.Length + item.Length + more.Length > ToolApprovalRequests.MaxSummaryLength + (longest == int.MaxValue ? more.Length : 0))
            {
                return text.Append(more).ToString();
            }

            text.Append(separator).Append(item);
        }

        return text.ToString();
    }

    private static string Cut(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        // Never half of a character that takes two, such as an emoji.
        var end = char.IsHighSurrogate(text[length - 2])
            ? length - 2
            : length - 1;

        return string.Concat(text.AsSpan(0, end).TrimEnd(), "…");
    }
}
