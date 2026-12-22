using AngleSharp.Dom;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Reads the <c>style</c> attribute of an element of a document to sign, as the sanitizer writes it: one declaration per
/// property, in lowercase names.
/// </summary>
internal static class InlineStyle
{
    /// <summary>
    /// Gets the words of a property's value, in lowercase.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="property">The name of the property, such as <c>display</c>.</param>
    /// <returns>The words; none when the element doesn't set the property.</returns>
    public static string[] Get(IElement element, string property)
    {
        var style = element.GetAttribute("style");
        string[] words = [];

        if (string.IsNullOrWhiteSpace(style))
        {
            return words;
        }

        foreach (var declaration in style.Split(';'))
        {
            var colon = declaration.IndexOf(':', StringComparison.Ordinal);

            if (colon > 0 && declaration.AsSpan(0, colon).Trim().Equals(property, StringComparison.OrdinalIgnoreCase))
            {
                // The last one counts, as in a browser.
                words = declaration[(colon + 1)..]
                    .Replace("!important", string.Empty, StringComparison.OrdinalIgnoreCase)
                    .ToLowerInvariant()
                    .Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            }
        }

        return words;
    }

    /// <summary>
    /// Gets whether the element's own style strikes its text out.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>Whether it does, or <see langword="null"/> when its style doesn't say.</returns>
    public static bool? IsStruckOut(IElement element)
    {
        string[] decoration = [.. Get(element, "text-decoration"), .. Get(element, "text-decoration-line")];

        return decoration.Length == 0 ? null : decoration.Contains("line-through");
    }
}
