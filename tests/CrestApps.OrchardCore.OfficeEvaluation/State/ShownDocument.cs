using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// How an area of the company's state shows a kind of document.
/// </summary>
/// <param name="Area">The area.</param>
/// <param name="GetKey">Gets what the area's record and the document have in common: the id the site knows the record by.</param>
/// <param name="Names">The facts of the area that show a field of the document, when they have another name.</param>
/// <param name="As">The fact of the area's record that shows the whole document, such as the lines of a statement, or <see langword="null"/> when the document is the record itself.</param>
internal sealed record ShownDocument(string Area, Func<JsonObject, string> GetKey, IReadOnlyDictionary<string, string[]> Names, string As = null)
{
    /// <summary>
    /// Gets the facts of the area that show a field. A part of a content item and everything in it can have one entry.
    /// </summary>
    public IReadOnlyList<string> GetNames(string field)
    {
        if (Names.TryGetValue(field, out var names))
        {
            return names;
        }

        var dot = field.IndexOf('.', StringComparison.Ordinal);

        return dot < 0 ? [field] : Names.GetValueOrDefault(field.Substring(0, dot)) ?? [field.Substring(dot + 1)];
    }
}
