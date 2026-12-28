namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Makes a text the model gave safe for the filter parser of an admin list, so it can only be a text to search for and
/// never another filter.
/// </summary>
internal static class AdminListSearchText
{
    /// <summary>
    /// Keeps the text as a person would type it in the search box: words, AND, OR and NOT, and phrases in double quotes. A
    /// colon reads as a named filter and an open quote never closes; either makes the parser drop what follows, so such a
    /// text is searched as one phrase.
    /// </summary>
    /// <param name="text">The text to search for.</param>
    /// <returns>The filter text, or <see langword="null"/> when there is nothing to search for.</returns>
    public static string AsTyped(string text)
    {
        text = text?.Trim();

        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return !text.Contains(':') && text.Count(character => character == '"') % 2 == 0
            ? text
            : AsPhrase(text);
    }

    /// <summary>
    /// Makes the whole text one phrase in double quotes, which the parser reads as plain text whatever it holds.
    /// </summary>
    /// <param name="text">The text to search for.</param>
    /// <returns>The filter text, or <see langword="null"/> when there is nothing to search for.</returns>
    public static string AsPhrase(string text)
    {
        // The parser reads a backslash in a phrase as the start of an escape sequence, as in the user name CONTOSO\jane.
        var phrase = text?
            .Replace("\"", string.Empty, StringComparison.Ordinal)
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Trim();

        return string.IsNullOrEmpty(phrase)
            ? null
            : $"\"{phrase}\"";
    }
}
