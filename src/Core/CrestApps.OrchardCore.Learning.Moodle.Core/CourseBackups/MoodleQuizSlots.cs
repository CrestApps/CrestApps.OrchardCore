using System.Text.Json;
using System.Xml.Linq;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Reads the questions of a quiz: fixed ones, and random ones with the category they draw from, in the ways Moodle has
/// written them since version 3.
/// </summary>
internal static class MoodleQuizSlots
{
    /// <summary>
    /// Reads the slots of a quiz onto its activity.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <param name="quiz">The quiz element.</param>
    public static void Read(MoodleActivity activity, XElement quiz)
    {
        foreach (var instance in quiz.Element("question_instances")?.Elements("question_instance") ?? [])
        {
            var slot = new MoodleQuizSlot
            {
                Slot = (int)MoodleBackupReader.Long(MoodleBackupReader.Value(instance, "slot")),
                Page = (int)MoodleBackupReader.Long(MoodleBackupReader.Value(instance, "page")),
                MaxMark = MoodleBackupReader.Decimal(MoodleBackupReader.Value(instance, "maxmark")) ?? 1,
            };

            if (instance.Element("question_reference") is { } reference)
            {
                slot.BankEntryId = MoodleBackupReader.Value(reference, "questionbankentryid");
            }
            else if (instance.Element("question_set_reference") is { } set)
            {
                (slot.RandomCategoryId, slot.RandomIncludesSubcategories) = RandomFilter(MoodleBackupReader.Value(set, "filtercondition"));
            }
            else
            {
                // Moodle 3 refers to the question itself.
                slot.BankEntryId = MoodleBackupReader.Value(instance, "questionid");
            }

            activity.Slots.Add(slot);
        }

        activity.Slots = [.. activity.Slots.OrderBy(slot => slot.Slot)];
    }

    // Moodle 4.0-4.2 write {"questioncategoryid":"20","includingsubcategories":"0"}; Moodle 4.3 and later write
    // {"filter":{"category":{"values":[20],"filteroptions":{"includesubcategories":false}}}}.
    private static (string CategoryId, bool Subcategories) RandomFilter(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (null, false);
        }

        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, false);
            }

            if (root.TryGetProperty("questioncategoryid", out var category))
            {
                var subcategories = root.TryGetProperty("includingsubcategories", out var include) && Truthy(include);

                return (Text(category), subcategories);
            }

            if (root.TryGetProperty("filter", out var filter) &&
                filter.ValueKind == JsonValueKind.Object &&
                filter.TryGetProperty("category", out var categoryFilter) &&
                categoryFilter.ValueKind == JsonValueKind.Object &&
                categoryFilter.TryGetProperty("values", out var values) &&
                values.ValueKind == JsonValueKind.Array &&
                values.GetArrayLength() > 0)
            {
                var subcategories = categoryFilter.TryGetProperty("filteroptions", out var options) &&
                    options.ValueKind == JsonValueKind.Object &&
                    options.TryGetProperty("includesubcategories", out var include) &&
                    Truthy(include);

                return (Text(values[0]), subcategories);
            }
        }
        catch (JsonException)
        {
            // A filter Moodle did not write is read as no category: the random slot is then not imported.
        }

        return (null, false);

        static string Text(JsonElement value)
            => value.ValueKind == JsonValueKind.Number ? value.GetRawText() : value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        static bool Truthy(JsonElement value)
            => value.ValueKind == JsonValueKind.True || (value.ValueKind == JsonValueKind.String && value.GetString() is "1" or "true") || (value.ValueKind == JsonValueKind.Number && value.GetRawText() != "0");
    }
}
