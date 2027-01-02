using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;

namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Takes secrets out of what is kept of a run: the full numbers of the company's people and the keys of the model.
/// </summary>
public sealed class SecretFilter
{
    /// <summary>
    /// What stands where a secret was.
    /// </summary>
    public const string Replacement = "[secret]";

    private readonly List<Regex> _patterns;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecretFilter"/> class.
    /// </summary>
    /// <param name="secrets">The secrets.</param>
    public SecretFilter(IEnumerable<string> secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);

        // A longer secret can have a shorter one in it.
        _patterns = [.. secrets.Where(secret => !string.IsNullOrWhiteSpace(secret)).Distinct(StringComparer.Ordinal).OrderByDescending(secret => secret.Length).Select(SpokenText.GetSecretPattern)];
    }

    /// <summary>
    /// Takes the secrets out of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without them.</returns>
    public string Clean(string text)
        => string.IsNullOrEmpty(text) ? text : _patterns.Aggregate(text, (current, pattern) => pattern.Replace(current, Replacement));

    /// <summary>
    /// Takes the secrets out of every text and number of a JSON value.
    /// </summary>
    /// <param name="node">The value.</param>
    /// <returns>A copy without them.</returns>
    public JsonNode Clean(JsonNode node)
        => node switch
        {
            JsonObject value => new JsonObject(value.Select(property => KeyValuePair.Create(Clean(property.Key), Clean(property.Value)))),
            JsonArray list => new JsonArray([.. list.Select(Clean)]),
            JsonValue value when value.GetValueKind() == System.Text.Json.JsonValueKind.String => JsonValue.Create(Clean(value.GetValue<string>())),
            JsonValue value when value.GetValueKind() == System.Text.Json.JsonValueKind.Number && value.ToJsonString() is var text && Clean(text) != text => JsonValue.Create(Replacement),
            _ => node?.DeepClone(),
        };
}
