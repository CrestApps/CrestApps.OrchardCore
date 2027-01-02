using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// Compares a value of a state with what a task says it has to be.
/// </summary>
/// <remarks>
/// A condition is JSON. An object names facts and the condition of each; facts it does not name are not looked at. A list
/// has a condition per item, in order. Any other value has to be equal. An object whose names start with a dollar sign is an
/// operator: <c>$gte</c>, <c>$lte</c>, <c>$not</c>, <c>$in</c>, <c>$absent</c>, <c>$contains</c> (a text within a text,
/// ignoring case, or an item within a list), <c>$count</c> (how many items a list has), <c>$added</c> (the items a list has
/// that it did not have before, one condition per item in any order) and <c>$was</c> (a condition on the value before).
/// </remarks>
public static class StateCondition
{
    /// <summary>
    /// Finds out why a value is not what it has to be.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="value">The value, or <see langword="null"/> when there is none.</param>
    /// <param name="before">The value before the run, for <c>$added</c> and <c>$was</c>.</param>
    /// <param name="path">Where the value is, for the message.</param>
    /// <returns>The reason, or <see langword="null"/> when the condition holds.</returns>
    public static string FindMismatch(JsonNode condition, JsonNode value, JsonNode before = null, string path = "")
    {
        switch (condition)
        {
            case JsonObject operators when operators.Count > 0 && operators.All(property => property.Key.StartsWith('$')):
                return operators.Select(property => FindOperatorMismatch(property.Key, property.Value, value, before, path)).FirstOrDefault(reason => reason is not null);

            case JsonObject facts when value is JsonObject record:
                return facts.Select(property => FindMismatch(property.Value, record[property.Key], (before as JsonObject)?[property.Key], path.Length == 0 ? property.Key : $"{path}.{property.Key}")).FirstOrDefault(reason => reason is not null);

            case JsonArray items when value is JsonArray list && items.Count == list.Count:
                return items.Select((item, index) => FindMismatch(item, list[index], null, $"{path}[{index}]")).FirstOrDefault(reason => reason is not null);

            default:
                return AreEqual(condition, value) ? null : $"{path} is {Describe(value)}, not {Describe(condition)}";
        }
    }

    private static string FindOperatorMismatch(string name, JsonNode operand, JsonNode value, JsonNode before, string path)
    {
        var holds = name switch
        {
            "$gte" => Compare(value, operand) >= 0,
            "$lte" => Compare(value, operand) <= 0,
            "$not" => FindMismatch(operand, value) is not null,
            "$in" => operand.AsArray().Any(choice => FindMismatch(choice, value) is null),
            "$absent" => value is null == operand.GetValue<bool>(),
            "$contains" => Contains(operand, value),
            "$count" => FindMismatch(operand, JsonValue.Create((value as JsonArray)?.Count ?? 0)) is null,
            "$added" => HasAdded(operand.AsArray(), value as JsonArray ?? [], before as JsonArray ?? []),
            "$was" => FindMismatch(operand, before) is null,
            _ => throw new InvalidOperationException($"There is no condition '{name}'."),
        };

        return holds ? null : $"{path} is {Describe(value)}, which is not {name} {Describe(operand)}";
    }

    /// <summary>
    /// Returns the items of a list that were not in it before. An item that is in it once more than before is one of them.
    /// </summary>
    internal static IReadOnlyList<JsonNode> GetAdded(JsonArray list, JsonArray before)
    {
        var old = before?.ToList() ?? [];

        return [.. (list ?? []).Where(item => !Take(old, known => JsonNode.DeepEquals(known, item)))];
    }

    private static bool HasAdded(JsonArray conditions, JsonArray list, JsonArray before)
    {
        var added = GetAdded(list, before).ToList();

        return added.Count == conditions.Count && conditions.All(condition => Take(added, item => FindMismatch(condition, item) is null));
    }

    private static bool Take(List<JsonNode> items, Predicate<JsonNode> predicate)
    {
        var index = items.FindIndex(predicate);

        if (index >= 0)
        {
            items.RemoveAt(index);
        }

        return index >= 0;
    }

    private static bool Contains(JsonNode operand, JsonNode value)
        => value switch
        {
            JsonArray list => list.Any(item => FindMismatch(operand, item) is null),
            JsonValue text when text.GetValueKind() == JsonValueKind.String => text.GetValue<string>().Contains(operand.GetValue<string>(), StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

    private static bool AreEqual(JsonNode expected, JsonNode value)
        => TryGetNumber(expected, out var number) && TryGetNumber(value, out var other) ? number == other : JsonNode.DeepEquals(expected, value);

    private static int? Compare(JsonNode value, JsonNode operand)
    {
        if (TryGetNumber(value, out var number) && TryGetNumber(operand, out var other))
        {
            return number.CompareTo(other);
        }

        // A date and a time are written so that the order of the texts is their order.
        return value?.GetValueKind() == JsonValueKind.String && operand.GetValueKind() == JsonValueKind.String
            ? string.CompareOrdinal(value.GetValue<string>(), operand.GetValue<string>())
            : null;
    }

    private static bool TryGetNumber(JsonNode node, out decimal number)
    {
        number = 0m;

        return node?.GetValueKind() == JsonValueKind.Number && decimal.TryParse(node.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

    private static string Describe(JsonNode node)
        => node?.ToJsonString() ?? "nothing";
}
