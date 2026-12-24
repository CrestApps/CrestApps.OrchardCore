using System.Text;

namespace CrestApps.OrchardCore.Reports.Designer;

/// <summary>
/// Fills the templates of a column link (<see cref="ReportColumnLink"/>): <c>{value}</c> stands for the cell's own
/// value and <c>{columnId}</c> for the value of another column of the same row.
/// </summary>
public static class ReportLinkTemplates
{
    /// <summary>
    /// The placeholder of the cell's own value.
    /// </summary>
    public const string ValuePlaceholder = "value";

    /// <summary>
    /// The longest template kept.
    /// </summary>
    public const int MaxLength = 2000;

    /// <summary>
    /// Fills the address of a link. Values are URL-encoded, except when the whole template is one placeholder, whose
    /// value is the address itself.
    /// </summary>
    /// <param name="template">The address template.</param>
    /// <param name="resolve">Returns the raw text of a placeholder (a column identifier or <c>value</c>), or
    /// <see langword="null"/> when it names nothing.</param>
    /// <returns>The address, or <see langword="null"/> when the template or the address is empty.</returns>
    public static string FillUrl(string template, Func<string, string> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);

        if (string.IsNullOrWhiteSpace(template))
        {
            return null;
        }

        var trimmed = template.Trim();

        if (IsSinglePlaceholder(trimmed, out var single))
        {
            var whole = resolve(single)?.Trim();

            return string.IsNullOrEmpty(whole) ? null : whole;
        }

        // An email address keeps its @ and a phone number its +, which their schemes read literally.
        var keepAddress = trimmed.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("tel:", StringComparison.OrdinalIgnoreCase);
        var url = Fill(trimmed, name =>
        {
            var encoded = Uri.EscapeDataString(resolve(name) ?? string.Empty);

            return keepAddress ? encoded.Replace("%40", "@", StringComparison.Ordinal).Replace("%2B", "+", StringComparison.Ordinal) : encoded;
        });

        return string.IsNullOrWhiteSpace(url) ? null : url;
    }

    /// <summary>
    /// Fills the text of a link with values as the report shows them.
    /// </summary>
    /// <param name="template">The text template.</param>
    /// <param name="resolve">Returns the shown text of a placeholder, or <see langword="null"/> when it names
    /// nothing.</param>
    /// <returns>The text.</returns>
    public static string FillText(string template, Func<string, string> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);

        return string.IsNullOrEmpty(template) ? string.Empty : Fill(template, name => resolve(name) ?? string.Empty);
    }

    /// <summary>
    /// Lists the placeholders a template names, without the braces.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <returns>The placeholder names, in order.</returns>
    public static IReadOnlyList<string> GetPlaceholders(string template)
    {
        var names = new List<string>();

        Fill(template ?? string.Empty, name =>
        {
            names.Add(name);

            return string.Empty;
        });

        return names;
    }

    private static bool IsSinglePlaceholder(string template, out string name)
    {
        name = null;

        if (template.Length < 3 || template[0] != '{' || template[^1] != '}')
        {
            return false;
        }

        var inner = template[1..^1];

        if (!IsName(inner))
        {
            return false;
        }

        name = inner;

        return true;
    }

    // Replaces each {name} whose name is a valid identifier; any other brace is kept as typed.
    private static string Fill(string template, Func<string, string> replace)
    {
        var builder = new StringBuilder(template.Length);
        var index = 0;

        while (index < template.Length)
        {
            var open = template.IndexOf('{', index);

            if (open < 0)
            {
                builder.Append(template, index, template.Length - index);

                break;
            }

            var close = template.IndexOf('}', open + 1);

            if (close < 0)
            {
                builder.Append(template, index, template.Length - index);

                break;
            }

            var name = template.Substring(open + 1, close - open - 1);

            if (!IsName(name))
            {
                builder.Append(template, index, open - index + 1);
                index = open + 1;

                continue;
            }

            builder.Append(template, index, open - index);
            builder.Append(replace(name));
            index = close + 1;
        }

        return builder.ToString();
    }

    private static bool IsName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 100)
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }
}
