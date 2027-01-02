using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using OrchardCore.ContentManagement;
using OrchardCore.Lists.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Tells whether somebody changed an item of a course since the move left it, by what the item and its questions say.
/// Publishing it, or saving it as it is, is no change.
/// </summary>
internal static class MoodleItemVersion
{
    /// <summary>
    /// Gets the version of an item.
    /// </summary>
    /// <param name="item">The item, or <see langword="null"/> when it was deleted.</param>
    /// <param name="questions">What the survey of a quiz or a survey holds, or <see langword="null"/>.</param>
    /// <returns>The version, or <see langword="null"/>.</returns>
    public static string Of(ContentItem item, JsonNode questions)
    {
        if (item is null)
        {
            return null;
        }

        var values = new List<string> { item.DisplayText };

        Collect(((JsonNode)item.Content)?.DeepClone(), string.Empty, values);
        Collect(questions, "questions", values);

        return MoodleHash.Of(values);
    }

    private static void Collect(JsonNode node, string path, List<string> values)
    {
        switch (node)
        {
            case JsonObject properties:
                foreach (var (name, value) in properties.OrderBy(property => property.Key, StringComparer.Ordinal).Select(property => (property.Key, property.Value)))
                {
                    var child = $"{path}.{name}";

                    if (!IsPlace(child))
                    {
                        Collect(value, child, values);
                    }
                }

                break;

            case JsonArray items:
                foreach (var (index, value) in items.Index())
                {
                    Collect(value, $"{path}[{index}]", values);
                }

                break;

            // An editor writes an empty value where the import wrote none.
            case not null when node.ToString() is { Length: > 0 } text:
                values.Add(path);
                values.Add(text);
                break;
        }
    }

    // Where the item is in the course and how much it counts, which the import of the item never changes.
    private static bool IsPlace(string path)
        => path is $".{nameof(ContainedPart)}"
            or $".{nameof(CourseItemPart)}.{nameof(CourseItemPart.Weight)}"
            or $".{nameof(CourseItemPart)}.{nameof(CourseItemPart.GradeCategoryId)}";
}
