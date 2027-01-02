using System.Text;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.MoodleExporter.Configuration;

/// <summary>
/// The plain values of a <c>config.php</c>. The file is read as text and never run, so a value it computes isn't known.
/// </summary>
internal sealed partial class MoodleConfig
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _computed = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the settings that are computed, or given more than one value.
    /// </summary>
    public IReadOnlyCollection<string> Computed => _computed;

    /// <summary>
    /// Gets whether Moodle adds a secret to the passwords before it hashes them. The secret itself is never read.
    /// </summary>
    public bool HasPeppers { get; private init; }

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="php">The text of the file.</param>
    /// <returns>The values.</returns>
    public static MoodleConfig Read(string php)
    {
        ArgumentNullException.ThrowIfNull(php);

        var code = RemoveComments(php);
        var config = new MoodleConfig { HasPeppers = Peppers().IsMatch(code) };

        foreach (Match match in Assignment().Matches(code))
        {
            var name = match.Groups["name"].Value;

            if (name == "dboptions")
            {
                foreach (Match option in Option().Matches(match.Groups["value"].Value))
                {
                    config.Add(option.Groups["name"].Value, option.Groups["value"].Value.Trim());
                }
            }
            else
            {
                config.Add(name, match.Groups["value"].Value.Trim());
            }
        }

        return config;
    }

    /// <summary>
    /// Gets a value.
    /// </summary>
    /// <param name="name">The name, such as <c>dbhost</c>.</param>
    /// <returns>The value, or <see langword="null"/> when it isn't there or is computed.</returns>
    public string Get(string name)
        => _computed.Contains(name) ? null : _values.GetValueOrDefault(name);

    private void Add(string name, string expression)
    {
        if (ReadLiteral(expression) is not { } value)
        {
            _computed.Add(name);
        }
        else if (_values.TryGetValue(name, out var earlier) && earlier != value)
        {
            // Which of the two counts is decided by code that isn't run here.
            _computed.Add(name);
        }
        else
        {
            _values[name] = value;
        }
    }

    private static string ReadLiteral(string expression)
    {
        if (Plain().IsMatch(expression))
        {
            return expression.ToLowerInvariant() switch { "false" or "null" => string.Empty, "true" => "1", _ => expression };
        }

        if (expression.Length < 2 || expression[0] is not ('\'' or '"') || expression[^1] != expression[0])
        {
            return null;
        }

        var quote = expression[0];
        var value = new StringBuilder();

        for (var index = 1; index < expression.Length - 1; index++)
        {
            var character = expression[index];

            if (character == quote || (quote == '"' && character is '$' or '{'))
            {
                // Several strings put together, or a variable inside one.
                return null;
            }

            if (character == '\\' && index + 1 < expression.Length - 1)
            {
                var next = expression[index + 1];

                if (next == '\\' || next == quote || (quote == '"' && next == '$'))
                {
                    value.Append(next);
                    index++;

                    continue;
                }

                if (quote == '"')
                {
                    return null;
                }
            }

            value.Append(character);
        }

        return value.ToString();
    }

    // Comments go, strings stay as they are: a password may have a # in it.
    private static string RemoveComments(string php)
        => CommentOrString().Replace(php, match => match.Value[0] is '\'' or '"' ? match.Value : " ");

    [GeneratedRegex("""'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*"|/\*.*?\*/|//[^\r\n]*|\#[^\r\n]*""", RegexOptions.Singleline)]
    private static partial Regex CommentOrString();

    [GeneratedRegex("""\$CFG->(?<name>\w+)\s*=(?![=>])\s*(?<value>(?:'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*"|[^;'"])*);""", RegexOptions.Singleline)]
    private static partial Regex Assignment();

    [GeneratedRegex("""['"](?<name>\w+)['"]\s*=>\s*(?<value>(?:'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*"|[^,'"\)\]])*)""", RegexOptions.Singleline)]
    private static partial Regex Option();

    [GeneratedRegex(@"\$CFG->passwordpeppers\s*(\[[^\]]*\]\s*)?=(?![=>])")]
    private static partial Regex Peppers();

    [GeneratedRegex(@"^(-?[0-9]+(\.[0-9]+)?|true|false|null)\z", RegexOptions.IgnoreCase)]
    private static partial Regex Plain();
}
