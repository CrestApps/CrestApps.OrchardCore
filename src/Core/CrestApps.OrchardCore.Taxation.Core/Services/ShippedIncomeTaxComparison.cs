using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Compares a recipe of shipped income tax rules with the rules and tables of a site. Only what the recipe says is
/// compared: a rule someone verified, renamed or paused on the site is still the same rule.
/// </summary>
public static class ShippedIncomeTaxComparison
{
    private static readonly HashSet<string> _notFigures = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(IncomeTaxRule.ItemId),
        nameof(IncomeTaxRule.Name),
        nameof(IncomeTaxRule.Enabled),
        nameof(IncomeTaxRule.NewPayerValue),
        nameof(IncomeTaxRule.SourceId),
        nameof(IncomeTaxRule.SourcePage),
        nameof(IncomeTaxRule.Evidence),
    };

    /// <summary>
    /// Compares a recipe with a site.
    /// </summary>
    /// <param name="id">The name the set is chosen by.</param>
    /// <param name="recipe">The recipe.</param>
    /// <param name="rules">The site's rules.</param>
    /// <param name="tables">The site's tax tables.</param>
    /// <returns>The comparison, or <see langword="null"/> when the recipe has no rule.</returns>
    public static ShippedIncomeTaxRules Compare(string id, JsonNode recipe, IReadOnlyList<IncomeTaxRule> rules, IEnumerable<TaxTable> tables)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(tables);

        var shippedRules = Entries(recipe, "Rules").ToList();

        if (shippedRules.Count == 0)
        {
            return null;
        }

        var tablesById = tables.ToDictionary(table => table.ItemId, StringComparer.Ordinal);
        var rulesById = rules.ToDictionary(rule => rule.ItemId, StringComparer.Ordinal);
        var entries = new List<ShippedIncomeTaxEntry>();

        foreach (var table in Entries(recipe, "TaxTables"))
        {
            entries.Add(Entry(table, isTable: true, Text(table, "ItemId") is { } tableId && tablesById.TryGetValue(tableId, out var existing) ? existing : null));
        }

        foreach (var rule in shippedRules)
        {
            var from = Text(rule, nameof(IncomeTaxRule.EffectiveFrom));
            var existing = Text(rule, "ItemId") is { } ruleId && rulesById.TryGetValue(ruleId, out var byId)
                ? byId
                : rules.FirstOrDefault(candidate => string.Equals(candidate.TaxCode, Text(rule, nameof(IncomeTaxRule.TaxCode)), StringComparison.OrdinalIgnoreCase)
                    && candidate.EffectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == from);

            entries.Add(Entry(rule, isTable: false, existing));
        }

        var first = shippedRules[0];

        return new ShippedIncomeTaxRules
        {
            Id = id,
            Jurisdiction = string.Join('-', (Text(first, nameof(IncomeTaxRule.CollectedBy)) ?? Text(first, nameof(IncomeTaxRule.Jurisdiction)) ?? string.Empty).Split('-').Take(2)),
            Year = int.Parse(Text(first, nameof(IncomeTaxRule.EffectiveFrom)).AsSpan(0, 4), CultureInfo.InvariantCulture),
            Entries = entries,
        };
    }

    /// <summary>
    /// Compares a record of a recipe with the site's. Every member the recipe writes counts.
    /// </summary>
    /// <param name="data">The record, as the recipe writes it.</param>
    /// <param name="name">What it is called.</param>
    /// <param name="shipped">The record.</param>
    /// <param name="existing">The site's record, or <see langword="null"/>.</param>
    /// <returns>The comparison.</returns>
    public static ShippedIncomeTaxEntry CompareRecord(JsonObject data, string name, object shipped, object existing)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(shipped);

        if (existing is null)
        {
            return new ShippedIncomeTaxEntry(Text(data, "ItemId"), name, IsTable: false, ShippedIncomeTaxState.New, [], data);
        }

        var (here, there) = (Read(existing), Read(shipped));
        var differences = data
            .Select(pair => pair.Key)
            .Where(field => !string.Equals(field, "ItemId", StringComparison.OrdinalIgnoreCase))
            .SelectMany(field => Differences(field, here[field], there[field]))
            .ToList();

        return new ShippedIncomeTaxEntry(Text(data, "ItemId"), name, IsTable: false, differences.Count == 0 ? ShippedIncomeTaxState.Same : ShippedIncomeTaxState.Different, differences, data);
    }

    // Of an object its members that differ, and of a list only the items the other doesn't have: some have thousands.
    private static IEnumerable<ShippedIncomeTaxDifference> Differences(string field, JsonNode site, JsonNode shipped)
    {
        if (Equal(site, shipped))
        {
            return [];
        }

        if (site is JsonObject before && shipped is JsonObject after)
        {
            return before.Select(pair => pair.Key).Union(after.Select(pair => pair.Key), StringComparer.Ordinal)
                .SelectMany(key => Differences($"{field}.{key}", before[key], after[key]));
        }

        if (site is JsonArray here && shipped is JsonArray there)
        {
            var (own, theirs) = (here.Select(Write).ToList(), there.Select(Write).ToList());
            var (removed, added) = (own.Except(theirs, StringComparer.Ordinal).ToList(), theirs.Except(own, StringComparer.Ordinal).ToList());

            if (removed.Count + added.Count > 0)
            {
                return [new ShippedIncomeTaxDifference(field, string.Join("\n", removed), string.Join("\n", added))];
            }
        }

        return [new ShippedIncomeTaxDifference(field, Write(site), Write(shipped))];
    }

    private static ShippedIncomeTaxEntry Entry(JsonObject data, bool isTable, object existing)
    {
        var name = Text(data, nameof(IncomeTaxRule.Name));
        var id = Text(data, "ItemId");

        if (existing is null)
        {
            return new ShippedIncomeTaxEntry(id, name, isTable, ShippedIncomeTaxState.New, [], data);
        }

        // Both read as the same type, so a date, a number or a list written another way isn't a difference.
        var site = Read(existing);
        var shipped = Read(data.Deserialize(existing.GetType(), JOptions.Default));
        var differences = data
            .Select(pair => pair.Key)
            .Where(field => !_notFigures.Contains(field) && !Equal(site[field], shipped[field]))
            .Select(field => new ShippedIncomeTaxDifference(field, Write(site[field]), Write(shipped[field])))
            .ToList();

        // The local rates of a list are said one by one.
        if (differences.FirstOrDefault(difference => difference.Field == nameof(IncomeTaxRule.Parameters)) is { } parameters)
        {
            var (before, after) = (site[parameters.Field] as JsonObject ?? [], shipped[parameters.Field] as JsonObject ?? []);

            differences.Remove(parameters);
            differences.AddRange(before.Select(pair => pair.Key).Union(after.Select(pair => pair.Key), StringComparer.Ordinal)
                .Where(key => !Equal(before[key], after[key]))
                .Select(key => new ShippedIncomeTaxDifference(key, Write(before[key]), Write(after[key]))));
        }

        return new ShippedIncomeTaxEntry(id, name, isTable, differences.Count == 0 ? ShippedIncomeTaxState.Same : ShippedIncomeTaxState.Different, differences, data);
    }

    private static JsonObject Read(object value)
        => JsonSerializer.SerializeToNode(value, value.GetType(), JOptions.Default)!.AsObject();

    private static bool Equal(JsonNode one, JsonNode other)
        => IsEmpty(one) ? IsEmpty(other) : !IsEmpty(other) && string.Equals(Write(one), Write(other), StringComparison.Ordinal);

    private static bool IsEmpty(JsonNode node)
        => node is null || (node is JsonValue text && text.TryGetValue<string>(out var written) && written.Length == 0) || (node is JsonObject { Count: 0 }) || (node is JsonArray { Count: 0 });

    private static string Write(JsonNode node)
        => node switch
        {
            null => string.Empty,
            JsonValue value when value.GetValueKind() == JsonValueKind.Number => value.Deserialize<decimal>().ToString("0.############", CultureInfo.InvariantCulture),
            JsonValue value when value.GetValueKind() == JsonValueKind.String => value.GetValue<string>(),
            JsonArray array => string.Join(", ", array.Select(Write)),
            JsonObject item => string.Join(" ", item.Where(pair => !IsEmpty(pair.Value)).Select(pair => $"{pair.Key} {Write(pair.Value)}")),
            _ => node.ToJsonString(),
        };

    private static IEnumerable<JsonObject> Entries(JsonNode recipe, string name)
        => (recipe?["steps"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(step => step[name] as JsonArray ?? []).OfType<JsonObject>();

    private static string Text(JsonObject data, string name)
        => data[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrEmpty(text) ? text : null;
}
