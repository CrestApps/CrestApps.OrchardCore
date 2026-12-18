using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// Counts of a text, and its readability when its language has a formula.
/// </summary>
public sealed partial class TextStatistics
{
    /// <summary>
    /// Gets the number of words.
    /// </summary>
    public int Words { get; private init; }

    /// <summary>
    /// Gets the number of sentences.
    /// </summary>
    public int Sentences { get; private init; }

    /// <summary>
    /// Gets the number of syllables, counted for English only.
    /// </summary>
    public int Syllables { get; private init; }

    /// <summary>
    /// Gets the number of sentences with more than 20 words.
    /// </summary>
    public int LongSentences { get; private init; }

    /// <summary>
    /// Gets the Flesch Reading Ease of the text, from 0 (hard) to 100 (easy), or <see langword="null"/> when the
    /// text is not English or too short to measure.
    /// </summary>
    public double? ReadingEase { get; private init; }

    /// <summary>
    /// Gets the Flesch–Kincaid grade level of the text, or <see langword="null"/>.
    /// </summary>
    public double? GradeLevel { get; private init; }

    /// <summary>
    /// Measures a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="culture">The culture of the text, such as <c>en-US</c>; readability is measured for English only.</param>
    /// <returns>The statistics.</returns>
    public static TextStatistics Measure(string text, string culture)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new TextStatistics();
        }

        var sentences = SplitSentences(text);
        var words = 0;
        var syllables = 0;
        var longSentences = 0;
        var english = IsEnglish(culture);

        foreach (var sentence in sentences)
        {
            var sentenceWords = WordPattern().Matches(sentence);

            words += sentenceWords.Count;

            if (sentenceWords.Count > 20)
            {
                longSentences++;
            }

            if (english)
            {
                foreach (Match word in sentenceWords)
                {
                    syllables += CountSyllables(word.Value);
                }
            }
        }

        double? ease = null;
        double? grade = null;

        if (english && words >= 50 && sentences.Count > 0)
        {
            var wordsPerSentence = (double)words / sentences.Count;
            var syllablesPerWord = (double)syllables / words;

            ease = Math.Round(Math.Clamp(206.835 - (1.015 * wordsPerSentence) - (84.6 * syllablesPerWord), 0, 100), 1);
            grade = Math.Round(Math.Max(0, (0.39 * wordsPerSentence) + (11.8 * syllablesPerWord) - 15.59), 1);
        }

        return new TextStatistics
        {
            Words = words,
            Sentences = sentences.Count,
            Syllables = syllables,
            LongSentences = longSentences,
            ReadingEase = ease,
            GradeLevel = grade,
        };
    }

    /// <summary>
    /// Counts the words of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of words.</returns>
    public static int CountWords(string text)
        => string.IsNullOrWhiteSpace(text) ? 0 : WordPattern().Count(text);

    /// <summary>
    /// Counts the syllables of an English word by its vowel groups, the usual estimate of readability tools.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>The number of syllables, at least 1.</returns>
    public static int CountSyllables(string word)
    {
        if (string.IsNullOrEmpty(word))
        {
            return 0;
        }

        var lower = word.ToLowerInvariant();

        if (lower.Length <= 3)
        {
            return 1;
        }

        // A silent final e (make, hope), but not -le after a consonant (table) or -ee (free).
        if (lower.EndsWith('e') && !lower.EndsWith("le", StringComparison.Ordinal) && !lower.EndsWith("ee", StringComparison.Ordinal))
        {
            lower = lower[..^1];
        }
        else if (lower.EndsWith("es", StringComparison.Ordinal) || lower.EndsWith("ed", StringComparison.Ordinal))
        {
            lower = lower[..^2];
        }

        var count = VowelGroupPattern().Count(lower);

        return Math.Max(1, count);
    }

    private static List<string> SplitSentences(string text)
        => SentenceEndPattern().Split(text)
            .Select(sentence => sentence.Trim())
            .Where(sentence => WordPattern().IsMatch(sentence))
            .ToList();

    private static bool IsEnglish(string culture)
        => string.IsNullOrEmpty(culture) || culture.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’\-][\p{L}\p{N}]+)*", RegexOptions.CultureInvariant)]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"(?<=[.!?…])\s+|\n+", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceEndPattern();

    [GeneratedRegex("[aeiouy]+", RegexOptions.CultureInvariant)]
    private static partial Regex VowelGroupPattern();
}
