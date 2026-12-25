using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// The guardrails every suggestion goes through, on the input a model reads and on the answer it gives: secrets
/// (passwords, card numbers) are removed, words a kind must never show are removed, and JSON answers are read from
/// whatever text surrounds them.
/// </summary>
public static partial class AISuggestionGuards
{
    /// <summary>
    /// What replaces a secret.
    /// </summary>
    public const string SecretReplacement = "[secret removed]";

    /// <summary>
    /// Removes secrets from a text: a password or PIN written after "password is" or "password:", and card numbers
    /// (13 to 19 digits, with spaces or dashes, that pass the Luhn check).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without its secrets.</returns>
    public static string RedactSecrets(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var redacted = SecretPhrase().Replace(text, SecretReplacement);

        return CardNumber().Replace(redacted, match => IsLuhnValid(match.Value) ? SecretReplacement : match.Value);
    }

    /// <summary>
    /// Removes words from a text, without regard to case.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="terms">The words, such as a customer's name or e-mail address.</param>
    /// <param name="replacement">What replaces each.</param>
    /// <returns>The text without the words.</returns>
    public static string RemoveTerms(string text, IEnumerable<string> terms, string replacement)
    {
        if (string.IsNullOrEmpty(text) || terms is null)
        {
            return text;
        }

        // Longer terms first, so "Pat Jones" goes before "Pat".
        foreach (var term in terms.Where(term => !string.IsNullOrWhiteSpace(term)).Select(term => term.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(term => term.Length))
        {
            text = Regex.Replace(text, Regex.Escape(term), replacement ?? string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }

        return text;
    }

    /// <summary>
    /// Finds the e-mail addresses in a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The addresses.</returns>
    public static IReadOnlyList<string> FindEmailAddresses(string text)
        => string.IsNullOrEmpty(text) ? [] : [.. EmailAddress().Matches(text).Select(match => match.Value).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Reads the JSON object in a model's answer, which may sit in a code fence or among words.
    /// </summary>
    /// <param name="text">The answer.</param>
    /// <returns>The object, or <see langword="null"/> when the answer holds none.</returns>
    public static JsonObject ReadJsonObject(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');

        if (start < 0 || end <= start)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text[start..(end + 1)]) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a string property of a JSON object.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The property.</param>
    /// <returns>The trimmed string, or <see langword="null"/>.</returns>
    public static string String(JsonObject value, string name)
        => value?[name] is JsonValue node && node.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    /// <summary>
    /// Reads a confidence from a JSON object: a number from 0 to 1, or a percent above 1.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The property.</param>
    /// <returns>The confidence from 0 to 1, or <see langword="null"/>.</returns>
    public static decimal? Confidence(JsonObject value, string name = "confidence")
    {
        if (value?[name] is not JsonValue node)
        {
            return null;
        }

        decimal number;

        if (node.TryGetValue<decimal>(out var direct))
        {
            number = direct;
        }
        else if (node.TryGetValue<string>(out var text) && decimal.TryParse(text.Trim().TrimEnd('%'), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
        {
            number = parsed;
        }
        else
        {
            return null;
        }

        if (number > 1)
        {
            number /= 100;
        }

        return Math.Clamp(Math.Round(number, 4), 0, 1);
    }

    /// <summary>
    /// Reads a list of strings of a JSON object.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The property.</param>
    /// <returns>The strings.</returns>
    public static IReadOnlyList<string> Strings(JsonObject value, string name)
        => value?[name] is JsonArray array
            ? [.. array.OfType<JsonValue>().Select(item => item.TryGetValue<string>(out var text) ? text?.Trim() : null).Where(text => !string.IsNullOrEmpty(text))]
            : [];

    /// <summary>
    /// Writes values as the JSON input of a model.
    /// </summary>
    /// <param name="value">The values.</param>
    /// <returns>The JSON.</returns>
    public static string ToInput(object value)
        => JsonSerializer.Serialize(value, _inputOptions);

    private static readonly JsonSerializerOptions _inputOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private static bool IsLuhnValid(string value)
    {
        var digits = new StringBuilder();

        foreach (var character in value)
        {
            if (char.IsAsciiDigit(character))
            {
                digits.Append(character);
            }
        }

        if (digits.Length is < 13 or > 19)
        {
            return false;
        }

        var sum = 0;
        var doubled = false;

        for (var index = digits.Length - 1; index >= 0; index--)
        {
            var digit = digits[index] - '0';

            if (doubled)
            {
                digit *= 2;

                if (digit > 9)
                {
                    digit -= 9;
                }
            }

            sum += digit;
            doubled = !doubled;
        }

        return sum % 10 == 0;
    }

    [GeneratedRegex(@"\b(?:temporary\s+|local\s+admin\s+|admin\s+|new\s+)?(?:password|passcode|passphrase|pin)\s*(?:is|was|:|=)\s*(?!(?:needed|required|wrong|incorrect|expired|correct|not|reset|changed|missing|locked|saved|old|new|the|a|an)\b)[^\s,;]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SecretPhrase();

    [GeneratedRegex(@"\b\d(?:[ -]?\d){12,18}\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CardNumber();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EmailAddress();
}
