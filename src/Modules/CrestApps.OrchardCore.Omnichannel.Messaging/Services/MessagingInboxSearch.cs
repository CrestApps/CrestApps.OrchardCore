namespace CrestApps.OrchardCore.Omnichannel.Messaging.Services;

/// <summary>
/// Reads what an agent typed in the workspace's search box into what the inbox query matches.
/// </summary>
public static class MessagingInboxSearch
{
    /// <summary>
    /// The shortest term the server searches for. A single character would match nearly every thread, so the page
    /// only narrows the rows on screen until the agent types more.
    /// </summary>
    public const int MinimumLength = 2;

    /// <summary>
    /// The most contacts whose name matches that the search looks for conversations with.
    /// </summary>
    public const int MaxContacts = 500;

    private const string PhoneSeparators = " +-().";

    /// <summary>
    /// Returns the term trimmed, or <see langword="null"/> when nothing was typed.
    /// </summary>
    /// <param name="term">The text from the search box.</param>
    /// <returns>The trimmed term, or <see langword="null"/>.</returns>
    public static string Normalize(string term)
    {
        var trimmed = term?.Trim();

        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// Returns whether the term is long enough for the server to search for.
    /// </summary>
    /// <param name="term">The trimmed term.</param>
    /// <returns><see langword="true"/> when the inbox query should be narrowed by it.</returns>
    public static bool IsSearchable(string term)
        => term is not null && term.Length >= MinimumLength;

    /// <summary>
    /// Returns what the contact's address must contain: the term as typed and, when it reads as a phone number written
    /// with spaces, dashes or brackets, its digits alone, since the address is stored as digits.
    /// </summary>
    /// <param name="term">The trimmed term.</param>
    /// <returns>One or two terms.</returns>
    public static IReadOnlyList<string> AddressTerms(string term)
    {
        if (string.IsNullOrEmpty(term))
        {
            return [];
        }

        var digitCount = 0;

        foreach (var character in term)
        {
            if (char.IsAsciiDigit(character))
            {
                digitCount++;
            }
            else if (!PhoneSeparators.Contains(character))
            {
                return [term];
            }
        }

        if (digitCount < MinimumLength)
        {
            return [term];
        }

        var digits = string.Concat(term.Where(char.IsAsciiDigit));

        return digits == term ? [term] : [term, digits];
    }
}
