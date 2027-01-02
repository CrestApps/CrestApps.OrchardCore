using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The business facts of a company at one moment, in a form two sites can be compared by: the records of each area by their
/// id, with the order of fields, the scale of amounts and the times the system keeps for itself left out.
/// </summary>
public sealed class CompanyState
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly SortedDictionary<string, SortedDictionary<string, JsonObject>> _areas = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Area, string Id), string> _sources = [];

    /// <summary>
    /// Gets the areas that were read, such as <c>invoices</c>.
    /// </summary>
    public IReadOnlyCollection<string> Areas => _areas.Keys;

    /// <summary>
    /// Gets the records of an area by their id. An area that was not read has none.
    /// </summary>
    /// <param name="area">The area.</param>
    public IReadOnlyDictionary<string, JsonObject> this[string area]
        => _areas.TryGetValue(area, out var records) ? records : new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);

    /// <summary>
    /// Adds an area, which may turn out to have no records.
    /// </summary>
    /// <param name="area">The area.</param>
    public void AddArea(string area)
        => _areas.TryAdd(area, new SortedDictionary<string, JsonObject>(StringComparer.Ordinal));

    /// <summary>
    /// Adds a record.
    /// </summary>
    /// <param name="area">The area.</param>
    /// <param name="id">The record's id. A second record with the same id gets a number behind it.</param>
    /// <param name="facts">The record's facts, an object of names and values. Empty values are left out.</param>
    /// <param name="sourceId">The id the site itself knows the record by, when it is not <paramref name="id"/>. It is no fact of the company, so it is not written.</param>
    public void Add(string area, string id, object facts, string sourceId = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        AddArea(area);

        var record = Normalize(facts);

        // Some ids are what people tell records apart by, such as a person and a day. When something was done twice, the second
        // record is one of its own.
        var unique = id;

        for (var number = 2; !_areas[area].TryAdd(unique, record); number++)
        {
            unique = $"{id} ({number})";
        }

        _sources[(area, unique)] = sourceId ?? id;
    }

    /// <summary>
    /// Writes facts the way a state has them, so that the same facts are equal.
    /// </summary>
    /// <param name="facts">An object of names and values.</param>
    /// <returns>The facts.</returns>
    public static JsonObject Normalize(object facts)
        => (JsonObject)Canonical(JsonSerializer.SerializeToNode(facts)) ?? [];

    /// <summary>
    /// Gets the id the site itself knows a record by.
    /// </summary>
    /// <param name="area">The area.</param>
    /// <param name="id">The record's id in the area.</param>
    /// <returns>The id, or <see langword="null"/> when the area has no such record.</returns>
    public string GetSourceId(string area, string id)
        => _sources.GetValueOrDefault((area, id));

    /// <summary>
    /// Writes the state as JSON that is the same text for the same facts.
    /// </summary>
    /// <returns>The JSON.</returns>
    public string ToJson()
    {
        var root = new JsonObject();

        foreach (var (area, records) in _areas)
        {
            var list = new JsonObject();

            foreach (var (id, record) in records)
            {
                list[id] = record.DeepClone();
            }

            root[area] = list;
        }

        return root.ToJsonString(_jsonOptions);
    }

    /// <summary>
    /// Returns the hash of the state, equal for two sites with the same facts.
    /// </summary>
    /// <returns>The hash, in hexadecimal.</returns>
    public string ComputeHash()
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(ToJson())));

    private static JsonNode Canonical(JsonNode node)
    {
        switch (node)
        {
            case JsonObject value:
                var sorted = new JsonObject();

                foreach (var (name, child) in value.OrderBy(property => property.Key, StringComparer.Ordinal))
                {
                    if (Canonical(child) is { } canonical)
                    {
                        sorted[name] = canonical;
                    }
                }

                return sorted.Count > 0 ? sorted : null;

            case JsonArray list:
                var items = new JsonArray();

                foreach (var item in list)
                {
                    if (Canonical(item) is { } canonical)
                    {
                        items.Add(canonical);
                    }
                }

                return items.Count > 0 ? items : null;

            case JsonValue value when value.GetValueKind() == JsonValueKind.Number:
                // 84.5 and 84.50 are the same amount.
                return JsonValue.Create(decimal.Parse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture) / 1.0000000000000000000000000000m);

            case JsonValue value when value.GetValueKind() == JsonValueKind.String && value.GetValue<string>().Length == 0:
                return null;

            default:
                return node?.DeepClone();
        }
    }
}
