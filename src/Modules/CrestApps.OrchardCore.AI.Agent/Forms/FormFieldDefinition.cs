using System.Text.Json.Nodes;
using OrchardCore.ContentManagement.Utilities;

namespace CrestApps.OrchardCore.AI.Agent.Forms;

/// <summary>
/// A field of a form, as a call describes it.
/// </summary>
internal sealed class FormFieldDefinition
{
    /// <summary>
    /// The kinds of field a form can have.
    /// </summary>
    public static readonly string[] Types = ["text", "email", "tel", "url", "number", "date", "time", "textarea", "select", "checkbox"];

    /// <summary>
    /// Gets the name the browser posts the value under. It has letters and digits only, so Liquid can read it.
    /// </summary>
    public string Name { get; private init; }

    /// <summary>
    /// Gets the label visitors read.
    /// </summary>
    public string Label { get; private init; }

    /// <summary>
    /// Gets the kind of field, one of <see cref="Types"/>.
    /// </summary>
    public string Type { get; private init; }

    /// <summary>
    /// Gets a value indicating whether the form is refused without a value.
    /// </summary>
    public bool Required { get; private init; }

    /// <summary>
    /// Gets the example text shown while the field is empty.
    /// </summary>
    public string Placeholder { get; private init; }

    /// <summary>
    /// Gets the choices of a select.
    /// </summary>
    public IReadOnlyList<string> Options { get; private init; } = [];

    /// <summary>
    /// Reads the fields of a call.
    /// </summary>
    /// <param name="items">The fields.</param>
    /// <param name="fields">The fields that were read.</param>
    /// <returns>What is wrong, or <see langword="null"/>.</returns>
    public static string TryRead(JsonArray items, out List<FormFieldDefinition> fields)
    {
        fields = [];

        foreach (var node in items ?? [])
        {
            if (node is not JsonObject item || GetString(item, "label") is not { } label)
            {
                return "every field needs a label.";
            }

            var type = GetString(item, "type")?.ToLowerInvariant() ?? "text";

            if (!Types.Contains(type, StringComparer.Ordinal))
            {
                return $"the field '{label}' has the type '{type}'. Use one of: {string.Join(", ", Types)}.";
            }

            var name = (GetString(item, "name") ?? label).ToSafeName();

            if (string.IsNullOrEmpty(name))
            {
                return $"give the field '{label}' a name of letters and digits.";
            }

            if (fields.Any(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return $"two fields have the name '{name}'. Give each one a name of its own.";
            }

            // The label is also the name of the value in the kept message, which has to be its own.
            if (fields.Any(field => string.Equals(field.Label, label, StringComparison.OrdinalIgnoreCase)))
            {
                return $"two fields have the label '{label}'. Give each one a label of its own.";
            }

            var options = (item["options"] as JsonArray ?? [])
                .Select(option => option is JsonValue value && value.TryGetValue<string>(out var text) ? text?.Trim() : null)
                .Where(option => !string.IsNullOrEmpty(option))
                .ToArray();

            if (type == "select" && options.Length == 0)
            {
                return $"the select '{label}' needs options.";
            }

            fields.Add(new FormFieldDefinition
            {
                Name = name,
                Label = label,
                Type = type,
                Required = item["required"] is JsonValue required && required.TryGetValue<bool>(out var isRequired) && isRequired,
                Placeholder = GetString(item, "placeholder"),
                Options = options,
            });
        }

        return fields.Count == 0 ? "give at least one field." : null;
    }

    private static string GetString(JsonObject item, string name)
        => item[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}
