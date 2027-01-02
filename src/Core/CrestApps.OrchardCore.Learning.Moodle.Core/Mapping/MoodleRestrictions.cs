using System.Text.Json;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Reads Moodle's availability JSON: a person named by e-mail address or user name (a profile condition "is equal to"),
/// an opening date, and every other condition reported by its type.
/// </summary>
public static class MoodleRestrictions
{
    /// <summary>
    /// Reads the restrictions of an activity.
    /// </summary>
    /// <param name="json">The availability JSON, or <see langword="null"/>.</param>
    /// <returns>The restrictions.</returns>
    public static MoodleRestriction Read(string json)
    {
        var restriction = new MoodleRestriction();

        if (string.IsNullOrWhiteSpace(json))
        {
            return restriction;
        }

        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });

            Walk(document.RootElement, restriction);
        }
        catch (JsonException)
        {
            // Availability Moodle did not write is read as none.
        }

        return restriction;
    }

    private static void Walk(JsonElement tree, MoodleRestriction restriction)
    {
        if (tree.ValueKind != JsonValueKind.Object || !tree.TryGetProperty("c", out var conditions) || conditions.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var condition in conditions.EnumerateArray())
        {
            if (condition.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            // A nested tree of conditions.
            if (condition.TryGetProperty("c", out _))
            {
                Walk(condition, restriction);

                continue;
            }

            var type = Text(condition, "type");

            switch (type)
            {
                case "profile" when Text(condition, "sf") is "email" or "username" && Text(condition, "op") == "isequalto" && !string.IsNullOrWhiteSpace(Text(condition, "v")):
                    restriction.People.Add((Text(condition, "sf"), Text(condition, "v").Trim()));
                    break;

                case "profile":
                    restriction.Unsupported.Add("profile:" + (Text(condition, "sf") ?? Text(condition, "cf") ?? "?"));
                    break;

                case "date" when Text(condition, "d") == ">=" && condition.TryGetProperty("t", out var time) && time.TryGetInt64(out var seconds) && seconds > 0:
                    restriction.OpensUtc = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
                    break;

                default:
                    restriction.Unsupported.Add(type ?? "?");
                    break;
            }
        }
    }

    private static string Text(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
