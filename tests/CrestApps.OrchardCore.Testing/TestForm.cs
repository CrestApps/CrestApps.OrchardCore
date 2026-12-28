using System.Net;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// Reads a form of a page the way a browser posts it: every field with its value as the page drew it (a checked box,
/// the selected options of a list, a text area's text), without the fields of a <c>&lt;template&gt;</c> (such as a
/// repeater's blank row, which a browser never posts) and without disabled fields. Post the fields back with a client of
/// <see cref="OrchardTestHost.CreateClientAsync"/>: the antiforgery token is one of them.
/// </summary>
public static partial class TestForm
{
    /// <summary>
    /// Reads the first form of a page whose action contains a text, or the first one that posts to its own page.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <param name="actionContains">A part of the form's action, such as <c>/agreements/edit/</c>, or <see langword="null"/>
    /// for the first form with <c>method="post"</c> and no action, which posts to the page's own address.</param>
    /// <returns>The form's action, <see langword="null"/> when it has none, and its fields in document order.</returns>
    public static (string Action, List<KeyValuePair<string, string>> Fields) Read(string html, string actionContains)
    {
        ArgumentNullException.ThrowIfNull(html);

        if (actionContains is not null)
        {
            ArgumentException.ThrowIfNullOrEmpty(actionContains);
        }

        // A browser posts no field of a template, and runs no script here.
        var page = TemplateRegex().Replace(ScriptRegex().Replace(html, string.Empty), string.Empty);

        foreach (Match form in FormRegex().Matches(page))
        {
            var attributes = Attributes(form.Groups["tag"].Value);

            var found = attributes.TryGetValue("action", out var action)
                ? actionContains is not null && action.Contains(actionContains, StringComparison.OrdinalIgnoreCase)
                : actionContains is null && attributes.TryGetValue("method", out var method) && string.Equals(method, "post", StringComparison.OrdinalIgnoreCase);

            if (!found)
            {
                continue;
            }

            var fields = new List<KeyValuePair<string, string>>();

            foreach (Match field in FieldRegex().Matches(form.Groups["body"].Value))
            {
                var tag = Attributes(field.Groups["open"].Value);

                if (!tag.TryGetValue("name", out var name) || string.IsNullOrEmpty(name) || tag.ContainsKey("disabled"))
                {
                    continue;
                }

                switch (field.Groups["kind"].Value.ToLowerInvariant())
                {
                    case "input":
                        var type = tag.TryGetValue("type", out var kind) ? kind.ToLowerInvariant() : "text";

                        if (type is "submit" or "button" or "reset" or "file" or "image")
                        {
                            break;
                        }

                        if (type is "checkbox" or "radio" && !tag.ContainsKey("checked"))
                        {
                            break;
                        }

                        fields.Add(new(name, tag.TryGetValue("value", out var value) ? value : type is "checkbox" or "radio" ? "on" : string.Empty));

                        break;

                    case "textarea":
                        // A browser drops the line break that follows the opening tag.
                        var text = WebUtility.HtmlDecode(field.Groups["inner"].Value);
                        fields.Add(new(name, text.StartsWith("\r\n", StringComparison.Ordinal) ? text[2..] : text.StartsWith('\n') ? text[1..] : text));

                        break;

                    case "select":
                        var options = OptionRegex().Matches(field.Groups["inner"].Value)
                            .Select(option => (Attributes: Attributes(option.Groups["tag"].Value), Text: WebUtility.HtmlDecode(option.Groups["text"].Value).Trim()))
                            .Where(option => !option.Attributes.ContainsKey("disabled"))
                            .ToList();
                        var selected = options.Where(option => option.Attributes.ContainsKey("selected")).ToList();

                        if (selected.Count == 0 && !tag.ContainsKey("multiple") && options.Count > 0)
                        {
                            selected.Add(options[0]);
                        }

                        fields.AddRange(selected.Select(option => new KeyValuePair<string, string>(name, option.Attributes.TryGetValue("value", out var optionValue) ? optionValue : option.Text)));

                        break;
                }
            }

            return (action, fields);
        }

        throw new InvalidOperationException($"The page has no form whose action contains '{actionContains}'.");
    }

    private static Dictionary<string, string> Attributes(string tag)
    {
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match attribute in AttributeRegex().Matches(tag))
        {
            var value = attribute.Groups["dq"].Success ? attribute.Groups["dq"].Value : attribute.Groups["sq"].Success ? attribute.Groups["sq"].Value : attribute.Groups["bare"].Value;
            attributes.TryAdd(attribute.Groups["name"].Value, WebUtility.HtmlDecode(value));
        }

        return attributes;
    }

    // A tag runs to the first ">" outside a quoted value: a value such as data-selected-text-format="count > 3" holds one.
    [GeneratedRegex(@"<script\b(?:[^>""']|""[^""]*""|'[^']*')*>.*?</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptRegex();

    [GeneratedRegex(@"<template\b(?:[^>""']|""[^""]*""|'[^']*')*>.*?</template>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TemplateRegex();

    [GeneratedRegex(@"(?<tag><form\b(?:[^>""']|""[^""]*""|'[^']*')*>)(?<body>.*?)</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FormRegex();

    [GeneratedRegex(@"(?<open><(?<kind>input)\b(?:[^>""']|""[^""]*""|'[^']*')*>)|(?<open><(?<kind>textarea|select)\b(?:[^>""']|""[^""]*""|'[^']*')*>)(?<inner>.*?)</\k<kind>>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FieldRegex();

    [GeneratedRegex(@"(?<tag><option\b(?:[^>""']|""[^""]*""|'[^']*')*>)(?<text>.*?)</option>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex OptionRegex();

    [GeneratedRegex(@"(?<name>[^\s=/>""']+)(?:\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<bare>[^\s>]+)))?", RegexOptions.Singleline)]
    private static partial Regex AttributeRegex();
}
