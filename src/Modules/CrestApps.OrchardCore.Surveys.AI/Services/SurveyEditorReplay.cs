using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// Replays a Surveys admin editor for the AI tools, the way its page posts it: it reads the values the display drivers
/// filled when the editor was built, lets the tool merge the model's changes over them, and then serves as the editor's
/// model updater, so every driver binds, checks and applies its whole view model on <c>UpdateEditorAsync</c> exactly as on
/// a form post. Errors the drivers add to <see cref="ModelState"/> name the fields.
/// </summary>
/// <remarks>
/// <para>
/// Each editor shape a driver builds with <c>Initialize&lt;TModel&gt;</c> is its view model (a proxy type that derives
/// from it), and its <c>Metadata.Prefix</c> is the prefix the driver binds with. The values are kept as a JSON tree by
/// prefix, such as <c>{ "SurveyQuestion": { "Title": "...", "Settings": { ... } } }</c>; several drivers of one model
/// share a prefix, as their form fields do.
/// </para>
/// <para>
/// A property marked <c>[BindNever]</c> is never bound, at any depth; at the top of a view model it is shown read-only
/// (the option lists and rule sources a field may use). A property whose name says it holds a secret, or marked
/// <see cref="SensitiveValueAttribute"/>, is neither shown nor accepted. A text that holds JSON, such as a condition
/// rule, is shown as JSON and may be given as JSON.
/// </para>
/// </remarks>
public sealed class SurveyEditorReplay : IUpdateModel
{
    private static readonly string[] _secretNameParts = ["password", "secret", "token", "apikey", "privatekey", "connectionstring"];

    // Values are shown and read with the view model's own property names, enums by name, numbers given as text accepted.
    private static readonly JsonSerializerOptions _showOptions = CreateOptions(bindableOnly: false);
    private static readonly JsonSerializerOptions _bindOptions = CreateOptions(bindableOnly: true);

    private readonly JsonObject _values = [];
    private readonly JsonObject _readOnly = [];
    private readonly List<string> _unreadable = [];

    /// <inheritdoc />
    public ModelStateDictionary ModelState { get; } = new();

    /// <summary>
    /// Gets the editors of the built editor that can't be read here (a shape with a form prefix and no view model). A
    /// post of the page would send their fields, a replay can't, so a tool refuses to save such an editor.
    /// </summary>
    public IReadOnlyList<string> Unreadable
        => _unreadable;

    /// <summary>
    /// Reads the values of a built editor.
    /// </summary>
    /// <param name="editor">The editor the display manager built with this replay as its updater.</param>
    /// <returns>This replay.</returns>
    public SurveyEditorReplay Capture(IShape editor)
    {
        if (editor is null)
        {
            return this;
        }

        foreach (var zone in editor.Properties)
        {
            if (zone.Value is IShape zoneShape)
            {
                Visit(zoneShape);
            }
        }

        return this;
    }

    /// <summary>
    /// Reads the values of an editor view model that is not built through display drivers, such as the designer's page
    /// editor, as if its page posted it with a prefix.
    /// </summary>
    /// <param name="model">The view model, filled with the current values.</param>
    /// <param name="prefix">The prefix its fields are kept under.</param>
    /// <param name="fixedFields">Fields that are neither shown nor changed, such as the ids the page carries.</param>
    /// <returns>This replay.</returns>
    public SurveyEditorReplay CaptureModel(object model, string prefix, params string[] fixedFields)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentException.ThrowIfNullOrEmpty(prefix);

        Read(model, model.GetType(), prefix);

        var section = Section(_values, prefix);

        foreach (var field in fixedFields ?? [])
        {
            section.Remove(field);
        }

        return this;
    }

    /// <summary>
    /// Describes the editor for the model: the fields it may change with their current values, and the read-only values
    /// that help fill them (option lists, rule sources). When every field shares one prefix, the prefix is left out.
    /// </summary>
    /// <returns>The fields and the read-only values.</returns>
    public JsonObject Describe()
        => new()
        {
            ["fields"] = ShowJsonTexts(Strip(_values).DeepClone()),
            ["readOnly"] = ShowJsonTexts(Strip(_readOnly).DeepClone()),
        };

    /// <summary>
    /// Merges the model's changes over the values read from the editor, after checking that each names a field the editor
    /// has. A list given replaces the whole list; an object is merged field by field.
    /// </summary>
    /// <param name="changes">The changes, by field name (and by prefix when the editor has several).</param>
    /// <returns>The problems; empty when every change names a field.</returns>
    public IReadOnlyList<string> Apply(JsonObject changes)
    {
        var errors = new List<string>();

        if (changes is null || changes.Count == 0)
        {
            return errors;
        }

        var target = _values;
        var readOnly = _readOnly;

        // With one prefix the model names fields without it.
        if (SinglePrefix() is { } prefix && !changes.Any(change => string.Equals(change.Key, prefix, StringComparison.OrdinalIgnoreCase)))
        {
            target = (JsonObject)_values[prefix];
            readOnly = _readOnly[prefix] as JsonObject ?? [];
        }

        Merge(target, readOnly, changes, string.Empty, errors);

        return errors;
    }

    /// <summary>
    /// Gets the errors the editors added while updating, each with the field it is about.
    /// </summary>
    /// <returns>The errors, such as <c>Name: The code needs letters...</c>.</returns>
    public IReadOnlyList<string> Errors()
    {
        var prefix = SinglePrefix();
        var errors = new List<string>();

        foreach (var (key, entry) in ModelState)
        {
            var field = prefix is not null && key.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase)
                ? key[(prefix.Length + 1)..]
                : string.Equals(key, prefix, StringComparison.OrdinalIgnoreCase) ? string.Empty : key;

            foreach (var error in entry.Errors)
            {
                var message = string.IsNullOrEmpty(error.ErrorMessage) ? error.Exception?.Message : error.ErrorMessage;

                errors.Add(string.IsNullOrEmpty(field) ? message : $"{field}: {message}");
            }
        }

        return errors;
    }

    /// <summary>
    /// Binds a value object from a JSON object the way the editor binds a view model: the properties the JSON names are
    /// set, <c>[BindNever]</c> and secret properties are left alone, and a text field given as JSON is kept as JSON text.
    /// For an editor that is not built through display drivers, such as the designer's page editor.
    /// </summary>
    /// <param name="target">The object to fill.</param>
    /// <param name="values">The values.</param>
    /// <param name="modelState">Where problems are written, keyed by field.</param>
    public static void Populate(object target, JsonObject values, ModelStateDictionary modelState)
        => PopulateObject(target, values, string.Empty, modelState);

    /// <summary>
    /// Writes the bindable values of an object as JSON, as <see cref="Describe"/> shows fields: secrets left out, JSON texts
    /// shown as JSON.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <returns>The values.</returns>
    public static JsonObject Show(object value)
    {
        var result = new JsonObject();

        if (value is null)
        {
            return result;
        }

        foreach (var property in Properties(value.GetType()))
        {
            if (IsBindNever(property) || !property.CanWrite)
            {
                continue;
            }

            if (TryToNode(property.GetValue(value), property.PropertyType, _bindOptions, out var node))
            {
                result[property.Name] = node;
            }
        }

        return (JsonObject)ShowJsonTexts(result);
    }

    /// <inheritdoc />
    public Task<bool> TryUpdateModelAsync<TModel>(TModel model)
        where TModel : class
        => TryUpdateModelAsync(model, string.Empty);

    /// <inheritdoc />
    public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix)
        where TModel : class
    {
        ArgumentNullException.ThrowIfNull(model);

        // A prefix the editor showed nothing for posts nothing, so the view model keeps what the driver put in it.
        if (Find(prefix) is JsonObject values)
        {
            PopulateObject(model, values, prefix ?? string.Empty, ModelState);
        }

        return Task.FromResult(TryValidateModel(model, prefix));
    }

    /// <inheritdoc />
    public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix, params Expression<Func<TModel, object>>[] includeExpressions)
        where TModel : class
        => TryUpdateModelAsync(model, prefix);

    /// <inheritdoc />
    public bool TryValidateModel(object model)
        => TryValidateModel(model, string.Empty);

    /// <inheritdoc />
    public bool TryValidateModel(object model, string prefix)
    {
        if (model is not null)
        {
            var results = new List<ValidationResult>();

            if (!Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true))
            {
                foreach (var result in results)
                {
                    foreach (var member in result.MemberNames.DefaultIfEmpty(string.Empty))
                    {
                        ModelState.AddModelError(Join(prefix, member), result.ErrorMessage ?? "The value is not valid.");
                    }
                }
            }
        }

        return ModelState.IsValid;
    }

    private void Visit(IShape shape)
    {
        if (GetViewModelType(shape) is { } modelType)
        {
            var prefix = shape.Metadata.Prefix;

            if (string.IsNullOrEmpty(prefix))
            {
                _unreadable.Add($"the editor '{shape.Metadata.Type}' has no form prefix");
            }
            else
            {
                Read(shape, modelType, prefix);
            }
        }
        else if (shape.Items is not { Count: > 0 } && !string.IsNullOrEmpty(shape.Metadata.Prefix))
        {
            _unreadable.Add($"the editor '{shape.Metadata.Type}' has no view model");
        }

        foreach (var item in shape.Items ?? [])
        {
            if (item is IShape child)
            {
                Visit(child);
            }
        }
    }

    private void Read(object model, Type modelType, string prefix)
    {
        var fields = Section(_values, prefix);
        JsonObject readOnly = null;

        foreach (var property in Properties(modelType))
        {
            var value = property.GetValue(model);

            if (IsBindNever(property) || !property.CanWrite || property.SetMethod?.IsPublic != true)
            {
                // What the editor shows beside the fields: option lists, rule sources, flags.
                if (TryReadOnly(value, property.PropertyType, out var shown))
                {
                    readOnly ??= Section(_readOnly, prefix);
                    readOnly[property.Name] = shown;
                }

                continue;
            }

            if (!TryToNode(value, property.PropertyType, _showOptions, out var node))
            {
                _unreadable.Add($"the field '{prefix}.{property.Name}' can't be read here");

                continue;
            }

            // Several cards of one view model: a card that left a field empty doesn't clear what another card filled.
            if (node is null && fields[property.Name] is not null)
            {
                continue;
            }

            fields[property.Name] = node;
        }
    }

    private static bool TryReadOnly(object value, Type type, out JsonNode node)
    {
        node = null;

        if (value is IEnumerable<SelectListItem> options)
        {
            node = new JsonArray([.. options.Where(option => option is not null).Select(option => (JsonNode)new JsonObject
            {
                ["value"] = option.Value,
                ["text"] = option.Text,
            })]);

            return true;
        }

        var underlying = Nullable.GetUnderlyingType(type) ?? type;

        if (underlying == typeof(string) || underlying.IsPrimitive || underlying.IsEnum || underlying == typeof(decimal))
        {
            return TryToNode(value, type, _showOptions, out node);
        }

        return false;
    }

    private static void Merge(JsonObject target, JsonObject readOnly, JsonObject changes, string path, List<string> errors)
    {
        foreach (var (name, value) in changes)
        {
            var fieldPath = Join(path, name);
            var key = target.Select(field => field.Key).FirstOrDefault(field => string.Equals(field, name, StringComparison.OrdinalIgnoreCase));

            if (key is null)
            {
                if (IsSecretName(name))
                {
                    errors.Add($"'{fieldPath}' is a secret; it is never shown or accepted here.");
                }
                else if (readOnly?.Any(field => string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase)) == true)
                {
                    errors.Add($"'{fieldPath}' is read-only; it only shows what a field may hold.");
                }
                else
                {
                    errors.Add($"'{fieldPath}' is not a field of this editor. The fields are: {string.Join(", ", target.Select(field => field.Key))}.");
                }

                continue;
            }

            // An object is changed field by field; any other value, a list included, replaces the field.
            if (value is JsonObject nested && target[key] is JsonObject existing)
            {
                Merge(existing, null, nested, Join(path, key), errors);

                continue;
            }

            target[key] = value?.DeepClone();
        }
    }

    private static void PopulateObject(object target, JsonObject values, string path, ModelStateDictionary modelState)
    {
        var properties = Properties(target.GetType());

        foreach (var (name, node) in values)
        {
            var property = properties.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));

            if (property is null || IsBindNever(property))
            {
                continue;
            }

            var fieldPath = Join(path, property.Name);
            var type = property.PropertyType;

            // A nested object is bound into the instance the view model already holds, as model binding does.
            if (node is JsonObject nested && IsComplex(type))
            {
                var existing = property.GetValue(target);

                if (existing is null && property.CanWrite && type.GetConstructor(Type.EmptyTypes) is not null)
                {
                    existing = Activator.CreateInstance(type);
                    property.SetValue(target, existing);
                }

                if (existing is not null)
                {
                    PopulateObject(existing, nested, fieldPath, modelState);
                }

                continue;
            }

            if (!property.CanWrite)
            {
                continue;
            }

            try
            {
                // A text field given as JSON, such as a condition rule, is posted as the JSON text the page writes, at any
                // depth (TextOrJsonConverter).
                var value = node?.Deserialize(type, _bindOptions);

                if (value is null && type.IsValueType && Nullable.GetUnderlyingType(type) is null)
                {
                    modelState.AddModelError(fieldPath, $"A value is required for {property.Name}.");

                    continue;
                }

                property.SetValue(target, value);
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or FormatException or ArgumentException)
            {
                modelState.AddModelError(fieldPath, $"The value '{node?.ToJsonString()}' is not valid for {property.Name}.");
            }
        }
    }

    private JsonNode Find(string prefix)
    {
        JsonNode node = _values;

        foreach (var part in (prefix ?? string.Empty).Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            node = node is JsonObject jsonObject
                ? jsonObject.FirstOrDefault(pair => string.Equals(pair.Key, part, StringComparison.OrdinalIgnoreCase)).Value
                : null;
        }

        return node;
    }

    private static JsonObject Section(JsonObject root, string prefix)
    {
        var node = root;

        foreach (var part in prefix.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (node[part] is not JsonObject child)
            {
                child = [];
                node[part] = child;
            }

            node = child;
        }

        return node;
    }

    private string SinglePrefix()
        => _values.Count == 1 && _values.First().Value is JsonObject ? _values.First().Key : null;

    private JsonNode Strip(JsonObject root)
        => SinglePrefix() is { } prefix ? root[prefix] ?? new JsonObject() : root;

    // A text that holds a JSON object or list, such as a condition rule or a list of rule sources, is shown as JSON.
    private static JsonNode ShowJsonTexts(JsonNode node)
    {
        switch (node)
        {
            case JsonObject jsonObject:
                foreach (var key in jsonObject.Select(pair => pair.Key).ToList())
                {
                    jsonObject[key] = ShowJsonTexts(jsonObject[key]);
                }

                return jsonObject;

            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    array[i] = ShowJsonTexts(array[i]?.DeepClone());
                }

                return array;

            case JsonValue value when value.TryGetValue<string>(out var text) && text.Length > 1 && text.TrimStart() is ['{' or '[', ..]:
                try
                {
                    return JsonNode.Parse(text);
                }
                catch (JsonException)
                {
                    return value;
                }

            default:
                return node;
        }
    }

    private static bool TryToNode(object value, Type type, JsonSerializerOptions options, out JsonNode node)
    {
        try
        {
            node = value is null ? null : JsonSerializer.SerializeToNode(value, type, options);

            return true;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            node = null;

            return false;
        }
    }

    private static Type GetViewModelType(IShape shape)
    {
        var type = shape.GetType();

        // A strongly typed shape derives from its view model: a proxy type built at run time, or a sealed type Orchard
        // Core's shape source generator writes at build time.
        while (type.BaseType is not null && (type.Assembly.IsDynamic || IsCompiledShapeType(type)))
        {
            type = type.BaseType;
        }

        return typeof(IShape).IsAssignableFrom(type) ? null : type;
    }

    private static bool IsCompiledShapeType(Type type)
        => type.IsSealed &&
            typeof(IShape).IsAssignableFrom(type) &&
            type.BaseType is { } baseType &&
            baseType != typeof(object) &&
            !typeof(IShape).IsAssignableFrom(baseType) &&
            baseType.Assembly != typeof(IShape).Assembly;

    private static List<PropertyInfo> Properties(Type type)
        => type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0 && !IsSecret(property))
            .ToList();

    private static bool IsBindNever(PropertyInfo property)
        => property.IsDefined(typeof(BindNeverAttribute), inherit: true);

    private static bool IsSecret(PropertyInfo property)
        => IsSecretName(property.Name) || property.IsDefined(typeof(SensitiveValueAttribute), inherit: true);

    private static bool IsSecretName(string name)
        => _secretNameParts.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase));

    private static bool IsComplex(Type type)
        => type != typeof(string) &&
            !type.IsValueType &&
            !typeof(IEnumerable).IsAssignableFrom(type);

    private static string Join(string path, string name)
        => string.IsNullOrEmpty(path) ? name : string.IsNullOrEmpty(name) ? path : $"{path}.{name}";

    private static JsonSerializerOptions CreateOptions(bool bindableOnly)
    {
        var resolver = new DefaultJsonTypeInfoResolver();

        // Secrets are never written or read, and a [BindNever] field is never bound, at any depth.
        resolver.Modifiers.Add(typeInfo =>
        {
            if (typeInfo.Kind != JsonTypeInfoKind.Object)
            {
                return;
            }

            for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
            {
                if (typeInfo.Properties[i].AttributeProvider is not PropertyInfo property)
                {
                    continue;
                }

                if (IsSecret(property) || (bindableOnly && IsBindNever(property)))
                {
                    typeInfo.Properties.RemoveAt(i);
                }
            }
        });

        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
        };

        options.Converters.Add(new JsonStringEnumConverter());
        options.Converters.Add(new TextOrJsonConverter());
        options.MakeReadOnly();

        return options;
    }

    // A text field takes a text, or JSON (an object, a list, a number or a yes or no) kept as its JSON text: the rules and
    // lists the designer's scripts write into hidden inputs.
    private sealed class TextOrJsonConverter : JsonConverter<string>
    {
        public override bool HandleNull
            => false;

        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString();
            }

            using var document = JsonDocument.ParseValue(ref reader);

            return document.RootElement.GetRawText();
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
            => writer.WriteStringValue(value);
    }
}
