using System.Text;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Reads the rules of a stylesheet, those inside media queries and other rules included.
/// </summary>
internal static class StylesheetReader
{
    /// <summary>
    /// Reads every declaration.
    /// </summary>
    /// <param name="stylesheet">The CSS.</param>
    /// <returns>Each declaration, with the whole selector it is for.</returns>
    public static List<StylesheetDeclaration> Read(string stylesheet)
    {
        var declarations = new List<StylesheetDeclaration>();
        var selectors = new Stack<string[]>();
        var current = Array.Empty<string>();
        var text = new StringBuilder();
        var rule = 0;
        var depth = 0;
        stylesheet ??= string.Empty;

        for (var index = 0; index < stylesheet.Length; index++)
        {
            var character = stylesheet[index];

            if (character == '/' && index + 1 < stylesheet.Length && stylesheet[index + 1] == '*')
            {
                var end = stylesheet.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = end < 0 ? stylesheet.Length : end + 1;
                text.Append(' ');
            }
            else if (character is '"' or '\'')
            {
                var end = index + 1;

                while (end < stylesheet.Length && stylesheet[end] != character)
                {
                    end += stylesheet[end] == '\\' ? 2 : 1;
                }

                text.Append(stylesheet, index, Math.Min(end + 1, stylesheet.Length) - index);
                index = end;
            }
            else if (character is '(' or ')')
            {
                // A data address has semicolons of its own.
                depth = Math.Max(0, depth + (character == '(' ? 1 : -1));
                text.Append(character);
            }
            else if (depth > 0)
            {
                text.Append(character);
            }
            else if (character == '{')
            {
                var prelude = text.ToString().Trim();
                text.Clear();
                selectors.Push(current);

                // A media query, a layer and the like change nothing about which element it is for.
                current = prelude.StartsWith('@') ? current : Combine(current, Split(prelude));
                rule++;
            }
            else if (character is '}' or ';')
            {
                Add();

                if (character == '}')
                {
                    current = selectors.Count > 0 ? selectors.Pop() : [];
                    rule++;
                }
            }
            else
            {
                text.Append(character);
            }
        }

        return declarations;

        void Add()
        {
            var declaration = text.ToString();
            var colon = declaration.IndexOf(':');
            text.Clear();

            if (colon <= 0)
            {
                return;
            }

            var property = declaration[..colon].Trim();
            var value = declaration[(colon + 1)..].Trim();

            foreach (var selector in current)
            {
                declarations.Add(new(rule, selector, property.StartsWith("--", StringComparison.Ordinal) ? property : property.ToLowerInvariant(), value));
            }
        }
    }

    private static string[] Combine(string[] parents, List<string> children)
        => parents.Length == 0
            ? [.. children]
            : [.. parents.SelectMany(parent => children.Select(child => child.Contains('&') ? child.Replace("&", parent, StringComparison.Ordinal) : $"{parent} {child}"))];

    // Splits a list of selectors, but not the list inside :is(...).
    private static List<string> Split(string selectors)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;

        for (var index = 0; index <= selectors.Length; index++)
        {
            var character = index < selectors.Length ? selectors[index] : ',';

            if (character is '(' or '[')
            {
                depth++;
            }
            else if (character is ')' or ']')
            {
                depth--;
            }
            else if (character == ',' && (depth <= 0 || index == selectors.Length))
            {
                if (selectors[start..index].Trim() is { Length: > 0 } part)
                {
                    parts.Add(part);
                }

                start = index + 1;
            }
        }

        return parts;
    }
}
