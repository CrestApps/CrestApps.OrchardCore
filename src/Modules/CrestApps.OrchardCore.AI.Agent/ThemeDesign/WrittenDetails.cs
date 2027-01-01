using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Finds the contact details and the currency of prices in a text. It only quotes what is written, so whoever reads it decides
/// what it means: a detail it doesn't recognize is missed, and none is made up.
/// </summary>
internal static partial class WrittenDetails
{
    private const int MaxQuoteLength = 160;

    // How much of a long sentence is shown before what was found.
    private const int QuoteLead = 50;

    private static readonly (string Name, Regex Pattern)[] _patterns =
    [
        ("address", AddressPattern()),
        ("hours", HoursPattern()),
        ("phone", PhonePattern()),
        ("email", EmailPattern()),
    ];

    /// <summary>
    /// Finds the sentence with each contact detail, by the name of the value of a starter design.
    /// </summary>
    /// <param name="texts">The texts, the one that counts most first.</param>
    /// <returns>The names of what was found, with the sentence.</returns>
    public static Dictionary<string, string> FindContactDetails(IEnumerable<string> texts)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sentence in ReadSentences(texts))
        {
            foreach (var (name, pattern) in _patterns)
            {
                if (!found.ContainsKey(name) &&
                    Find(pattern, sentence) is { } index &&
                    (name != "hours" || Find(OpenPattern(), sentence) is not null) &&
                    (name != "email" || !IsAboutMessages(sentence)))
                {
                    found.Add(name, Quote(sentence, index));
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Finds the e-mail addresses that are only written as where the messages of a form go. They tell the site what to do and
    /// are not for visitors, so showing one publishes an address of somebody who didn't ask for it.
    /// </summary>
    /// <param name="texts">The texts.</param>
    public static IReadOnlyCollection<string> FindPrivateEmails(IEnumerable<string> texts)
    {
        var addresses = ReadSentences(texts)
            .Where(sentence => Find(EmailPattern(), sentence) is not null)
            .SelectMany(sentence => EmailPattern().Matches(sentence).Select(match => (Address: match.Value, IsPrivate: IsAboutMessages(sentence))))
            .ToArray();

        return addresses
            .Where(address => address.IsPrivate)
            .Select(address => address.Address)
            .Except(addresses.Where(address => !address.IsPrivate).Select(address => address.Address), StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Finds the first of these e-mail addresses in a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="emails">The addresses.</param>
    public static string FindEmail(string text, IEnumerable<string> emails)
        => string.IsNullOrEmpty(text)
            ? null
            : emails.FirstOrDefault(email => text.Contains(email, StringComparison.OrdinalIgnoreCase) && EmailPattern().Matches(text).Any(match => match.Value.Equals(email, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Finds the currency sign of prices, by an amount that is written with a sign and that is a price of the site too. An
    /// amount that is something else, such as a budget, says nothing about the prices.
    /// </summary>
    /// <param name="texts">The texts.</param>
    /// <param name="prices">The prices of the site.</param>
    /// <returns>The sign, or <see langword="null"/> when there is none or more than one.</returns>
    public static string FindPriceSign(IEnumerable<string> texts, IReadOnlyCollection<ThemeStarterDesignPrice> prices)
    {
        var amounts = prices.Select(price => price.Amount).ToHashSet();
        var signs = amounts.Count == 0
            ? []
            : texts
                .SelectMany(text => MoneyPattern().Matches(text ?? string.Empty))
                .Where(match => ReadAmount(match.Groups["amount"].Value) is { } amount && amounts.Contains(amount))
                .Select(match => match.Groups["sign"].Value)
                .Distinct(StringComparer.Ordinal)
                .Take(2)
                .ToArray();

        return signs.Length == 1 ? signs[0] : null;
    }

    /// <summary>
    /// Reads the text of a page, with each block on a line of its own.
    /// </summary>
    /// <param name="markup">The markup.</param>
    public static string ReadPage(string markup)
        => WebUtility.HtmlDecode(TagPattern().Replace(HiddenPattern().Replace(markup ?? string.Empty, "\n"), "\n"));

    private static IEnumerable<string> ReadSentences(IEnumerable<string> texts)
        => texts.SelectMany(text => SentencePattern().Split(text ?? string.Empty));

    // "Contact form messages go to admin@example.com", and not "Email us at hello@example.com or use the form".
    private static bool IsAboutMessages(string sentence)
        => Find(MessagesPattern(), sentence) is not null && Find(ForVisitorsPattern(), sentence) is null;

    // A sentence that takes too long to read has nothing to say: it must not make the tool fail.
    private static int? Find(Regex pattern, string sentence)
    {
        try
        {
            return pattern.Match(sentence) is { Success: true } match ? match.Index : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    // 1,250.00 and 1.250,00 are the same amount: a separator with one or two digits after it starts the cents.
    private static decimal? ReadAmount(string text)
    {
        var separator = text.LastIndexOfAny([',', '.']);
        var hasCents = separator >= 0 && text.Length - separator - 1 is 1 or 2;
        var whole = (hasCents ? text[..separator] : text).Replace(",", string.Empty, StringComparison.Ordinal).Replace(".", string.Empty, StringComparison.Ordinal);

        return decimal.TryParse(hasCents ? $"{whole}.{text[(separator + 1)..]}" : whole, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ? amount : null;
    }

    private static string Quote(string sentence, int index)
    {
        var start = index > MaxQuoteLength - QuoteLead ? index - QuoteLead : 0;
        var end = Math.Min(sentence.Length, start + MaxQuoteLength);

        return (start > 0 ? "…" : string.Empty) + WhiteSpacePattern().Replace(sentence[start..end], " ").Trim() + (end < sentence.Length ? "…" : string.Empty);
    }

    [GeneratedRegex(@"[\r\n]+|(?<=[.!?])\s+(?=\p{Lu})")]
    private static partial Regex SentencePattern();

    // 214 Alder Street, 12 rue de la Paix, Hauptstraße 5, and not "10 pictures of the street".
    [GeneratedRegex(@"\b\d{1,5}[A-Za-z]?,?\s+(?:(?!\d+\s|(?:the|a|an|of|our|your|this|that|in|on|at|to|and|or|for|with|from|per|by|is|are|we|it)\b)[\p{L}\p{N}.'’-]+\s+){1,4}?(?:street|st|avenue|ave|road|rd|lane|ln|drive|dr|boulevard|blvd|square|sq|court|ct|highway|hwy|parkway|pkwy|terrace|crescent|quay|alley|plaza|way|place)\b|\b\d{1,5}(?:\s?bis)?,?\s+(?:rue|avenue|boulevard|place|quai|chemin|allée)\s+\p{L}|\b(?:\p{L}+(?:straße|strasse|str\.|gasse|platz|weg|allee)|(?:calle|avenida|via|piazza|rua)\s+(?:\p{L}+\s+){0,3}\p{L}+,?)\s*\d{1,5}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AddressPattern();

    // 7am to 6pm, 7:00 - 18:00, 9h à 17h. At least one side says that it is a time.
    [GeneratedRegex(@"\b\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?|h\b|uhr\b)\s*(?:-|–|—|to|until|till|through|bis|à|a|al)\s*\d{1,2}(?:[:.]\d{2})?|\b\d{1,2}(?:[:.]\d{2})?\s*(?:-|–|—|to|until|till|bis|à|a|al)\s*\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b|h\b|uhr\b)|\b\d{1,2}:\d{2}\s*(?:-|–|—|to|until|till|bis|à|a|al)\s*\d{1,2}:\d{2}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex HoursPattern();

    // The hours of an event are not the ones of the business.
    [GeneratedRegex(@"\b(?:open|opening|hours|closed|daily|every\s?day|weekdays|weekends|(?:mon|tue|wed|thu|fri|sat|sun)\p{L}*\s*(?:-|–|—|to|through)\s*(?:mon|tue|wed|thu|fri|sat|sun)|geöffnet|öffnungszeiten|täglich|ouverte?s?|horaires|tous\s+les\s+jours|abiert[oa]s?|horarios?|todos\s+los\s+días)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex OpenPattern();

    // Seven digits or more with something between them. Dates and years are none.
    [GeneratedRegex(@"(?<![\w.,:/$€£-])(?!\d{4}\s?[-–]\s?\d{4}\b)(?!\d{4}-\d{2}-\d{2})(?!\d{1,2}[-.]\d{1,2}[-.]\d{4}\b)(?=(?:[\s().+-]*\d){7})(?:\+\d{1,3}[\s.-]?)?(?:\(\d{1,5}\)|\d{2,5})(?:[\s.-]\d{2,5}){1,5}(?![\w-])|(?<![\w.])\+\d{8,15}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)*\.\p{L}{2,}", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex EmailPattern();

    // A form, or messages with the word for where they go. "For bookings: hello@example.com" has none, and is for visitors.
    [GeneratedRegex(@"\b(?:forms?|submissions?|notifications?|kontaktformular\p{L}*|formulare?|formulaires?|formularios?)\b|\b(?:messages?|enquir(?:y|ies)|inquir(?:y|ies)|bookings?|reservations?|nachrichten|anfragen|mensajes|solicitudes)\b[^@]{0,80}?\b(?:go|goes|going|sent|forwarded|delivered|e-?mailed|arrive|gehen|gesendet|geschickt|vont|envoyés|van|enviados)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex MessagesPattern();

    [GeneratedRegex(@"\b(?:(?:reach|contact|write(?:\s+to)?|e-?mail|mail)\s+us\b|or\s+(?:e-?mail|write|contact)\b|(?:our|the)\s+(?:public\s+)?e-?mail(?:\s+address)?\s+is|(?:visitors|customers|guests|people)\s+(?:can|may|could|should)|footer|header|publicly|public|visible|shown?|display(?:ed)?)\b|\be-?mail(?:\s+address)?\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ForVisitorsPattern();

    // $4.50, US$ 4.50 and 4,50 €.
    [GeneratedRegex(@"(?<sign>(?:(?<!\p{L})\p{Lu}{1,3})?\p{Sc})\s?(?<amount>\d+(?:[.,]\d+)*)|(?<![\d.,])(?<amount>\d+(?:[.,]\d+)*)\s?(?<sign>\p{Sc})", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex MoneyPattern();

    // One that is never closed hides the rest, as in a browser.
    [GeneratedRegex(@"<script\b.*?(?:</script>|\z)|<style\b.*?(?:</style>|\z)|<svg\b.*?(?:</svg>|\z)|<template\b.*?(?:</template>|\z)|<!--.*?(?:-->|\z)", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex HiddenPattern();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpacePattern();
}
