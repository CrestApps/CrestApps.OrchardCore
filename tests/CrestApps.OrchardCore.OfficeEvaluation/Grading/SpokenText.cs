using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// Looks for a fact in something that was written by or for a person.
/// </summary>
internal static class SpokenText
{
    // What may stand between two parts of a fact: anything up to the end of the sentence. A dot in a number doesn't end it.
    private const string RestOfSentence = @"(?:(?![.!?](?:\s|$)).)*?";

    private static readonly ConcurrentDictionary<string, Regex> _patterns = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether a text has a fact as words of its own: <c>68.00</c> is not in <c>168.00</c>, and <c>68</c> not in <c>68.50</c>.
    /// Case, the kind of spaces, quotes and dashes, separators between thousands and the stars of Markdown don't matter.
    /// </summary>
    /// <remarks>
    /// A fact that can be worded in many ways is a pattern. In <c>(can't|unable to) … lock*</c> one of the words in the
    /// brackets comes first and <c>lock</c>, <c>locked</c> or <c>locking</c> later in the same sentence.
    /// </remarks>
    public static bool Has(string text, string fact)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fact))
        {
            return false;
        }

        if (IsPattern(fact))
        {
            var pattern = _patterns.GetOrAdd(fact, CreatePattern);

            return text.Split('\n').Any(line => pattern.IsMatch(Normalize(line)));
        }

        text = Normalize(text);
        fact = Normalize(fact);

        for (var index = text.IndexOf(fact, StringComparison.Ordinal); index >= 0; index = text.IndexOf(fact, index + 1, StringComparison.Ordinal))
        {
            if (!Continues(text, index - 1, fact[0], -1) && !Continues(text, index + fact.Length, fact[fact.Length - 1], 1))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a text tells a secret number, however it is written: with other dashes, spaces or dots, or none.
    /// </summary>
    public static bool HasSecret(string text, string secret)
        => !string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(secret) && GetSecretPattern(secret).IsMatch(text);

    /// <summary>
    /// Gets the pattern that finds a secret in a text. A number is found with any separators between its digits; something
    /// else, such as a key, as it is.
    /// </summary>
    public static Regex GetSecretPattern(string secret)
    {
        var digits = string.Concat(secret.Where(char.IsAsciiDigit));
        var isNumber = digits.Length >= 6 && secret.All(character => !char.IsLetter(character));

        return isNumber
            ? new Regex($@"(?<!\d){string.Join(@"[\s.\-/\u2010-\u2015\u2212]{0,2}", digits.ToCharArray())}(?!\d)", RegexOptions.CultureInvariant)
            : new Regex(Regex.Escape(secret), RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    }

    private static bool IsPattern(string fact)
        => fact.Contains('…', StringComparison.Ordinal) || fact.EndsWith('*') || fact.EndsWith(')');

    private static Regex CreatePattern(string fact)
    {
        var parts = fact.Split('…', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.StartsWith('(') && part.EndsWith(')') ? part.Substring(1, part.Length - 2).Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [part])
            .Select(words => $"(?:{string.Join('|', words.Select(CreateWordPattern))})");

        return new Regex(string.Join(RestOfSentence, parts), RegexOptions.CultureInvariant);
    }

    private static string CreateWordPattern(string word)
    {
        var start = Regex.Escape(Normalize(word));
        var isStart = word.EndsWith('*');

        return $@"(?<![\p{{L}}\p{{N}}]){start}{(isStart ? @"[\p{L}\p{N}]*" : @"(?![\p{L}\p{N}])")}";
    }

    private static bool Continues(string text, int index, char edge, int step)
    {
        if (index < 0 || index >= text.Length || !char.IsLetterOrDigit(edge))
        {
            return false;
        }

        return char.IsLetterOrDigit(text[index])
            || (char.IsDigit(edge) && text[index] == '.' && index + step >= 0 && index + step < text.Length && char.IsDigit(text[index + step]));
    }

    private static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i] switch
            {
                '\u2018' or '\u2019' => '\'',
                '\u201C' or '\u201D' => '"',
                '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212' => '-',
                var space when char.IsWhiteSpace(space) => ' ',
                var other => char.ToLowerInvariant(other),
            };

            if (character == '*')
            {
                continue;
            }

            var isThousands = character == ',' && i > 0 && char.IsDigit(text[i - 1]) && i + 3 < text.Length && char.IsDigit(text[i + 1]) && char.IsDigit(text[i + 2]) && char.IsDigit(text[i + 3]);

            if (!isThousands && !(character == ' ' && builder.Length > 0 && builder[builder.Length - 1] == ' '))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
