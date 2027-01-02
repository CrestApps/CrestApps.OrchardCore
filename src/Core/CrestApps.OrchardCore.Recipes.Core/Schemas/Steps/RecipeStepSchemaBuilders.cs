using System.Text.Json.Nodes;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Builds the common parts of a recipe step schema. Modules use it to describe their own recipe steps.
/// </summary>
public static class RecipeStepSchemaBuilders
{
    /// <summary>
    /// Builds a JSON schema for a named recipe step with the specified properties and constraints.
    /// </summary>
    /// <param name="stepName">The name of the recipe step, added as a constant "name" property.</param>
    /// <param name="properties">The additional property definitions for the step schema.</param>
    /// <param name="requiredProperties">The names of properties that are required, in addition to "name".</param>
    /// <param name="additionalProperties">A value indicating whether the schema allows additional properties beyond those defined.</param>
    public static JsonSchema BuildNamedStep(
        string stepName,
        IEnumerable<(string Name, JsonSchemaBuilder Schema)> properties,
        IEnumerable<string> requiredProperties = null,
        bool additionalProperties = true)
    {
        var allProperties = new List<(string Name, JsonSchemaBuilder Schema)>
        {
            ("name", String()
                .Const(stepName)
                .Description($"Recipe step discriminator. Must be '{stepName}'.")),
        };

        allProperties.AddRange(properties);

        var builder = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(allProperties.ToDictionary(property => property.Name, property => property.Schema));

        var required = requiredProperties?.Prepend("name").ToArray() ?? ["name"];

        return builder
            .Required(required)
            .AdditionalProperties(additionalProperties)
            .Build();
    }

    /// <summary>
    /// Builds the schema of a step that sets settings, which reads its properties from the step itself, or from a nested object
    /// with the name of the step, as deployment plans export them.
    /// </summary>
    /// <param name="stepName">The name of the recipe step, which is also the name of the nested object.</param>
    /// <param name="createProperties">Creates the properties. It is called once for the step and once for the nested object.</param>
    public static JsonSchema BuildSettingsStep(string stepName, Func<IEnumerable<(string Name, JsonSchemaBuilder Schema)>> createProperties)
        => BuildNamedStep(stepName,
            [
                .. createProperties(),
                (stepName, Object(createProperties())
                    .Description("The same properties in a nested object, as deployment plans export them. When it is set, the properties of the step itself are ignored.")),
            ]);

    /// <summary>
    /// Creates the schema of a property that references a secret of the Orchard Core Secrets module.
    /// </summary>
    /// <param name="credential">The credential, for example "Facebook application secret".</param>
    public static JsonSchemaBuilder SecretName(string credential)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.String | SchemaValueType.Null)
            .Description($"The name of the secret (OrchardCore.Secrets feature) that holds the {credential}. It takes precedence over the protected value. The current value is kept when it is omitted, and an empty string stops using a secret. Create the secret with the 'Secrets' recipe step.");

    /// <summary>
    /// Creates the schema of the <c>name</c> of a recipe step that recipes write with different casings. Orchard Core ignores
    /// the case of the name of a step, but JSON schemas don't.
    /// </summary>
    /// <param name="stepName">The name of the recipe step, as its handler declares it and deployment plans export it.</param>
    /// <param name="otherCasings">The other casings that recipes use.</param>
    public static JsonSchemaBuilder StepName(string stepName, params string[] otherCasings)
        => String()
            .Enum([stepName, .. otherCasings])
            .Description($"Recipe step discriminator. Use '{stepName}'; Orchard Core ignores its case.");

    /// <summary>
    /// Creates a JSON schema builder for an array type with the specified item schema.
    /// </summary>
    /// <param name="items">The schema builder for items in the array.</param>
    /// <param name="minItems">The optional minimum number of items in the array.</param>
    public static JsonSchemaBuilder Array(JsonSchemaBuilder items, int? minItems = null)
    {
        var builder = new JsonSchemaBuilder()
            .Type(SchemaValueType.Array)
            .Items(items);

        if (minItems.HasValue)
        {
            builder = builder.MinItems((uint)minItems.Value);
        }

        return builder;
    }

    /// <summary>
    /// Creates a JSON schema builder for a boolean type.
    /// </summary>
    public static JsonSchemaBuilder Boolean()
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean);

    /// <summary>
    /// Creates a JSON schema builder for an integer type.
    /// </summary>
    public static JsonSchemaBuilder Integer()
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer);

    /// <summary>
    /// Creates a JSON schema builder for a number type.
    /// </summary>
    public static JsonSchemaBuilder Number()
        => new JsonSchemaBuilder().Type(SchemaValueType.Number);

    /// <summary>
    /// Creates a JSON schema builder for the null type.
    /// </summary>
    public static JsonSchemaBuilder Null()
        => new JsonSchemaBuilder().Type(SchemaValueType.Null);

    /// <summary>
    /// Creates a JSON schema builder for an object type with optional properties and constraints.
    /// </summary>
    /// <param name="properties">The optional property definitions for the object schema.</param>
    /// <param name="requiredProperties">The optional names of properties that are required.</param>
    /// <param name="additionalProperties">A value indicating whether the schema allows additional properties beyond those defined.</param>
    public static JsonSchemaBuilder Object(
        IEnumerable<(string Name, JsonSchemaBuilder Schema)> properties = null,
        IEnumerable<string> requiredProperties = null,
        bool additionalProperties = true)
    {
        var builder = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object);

        if (properties is not null)
        {
            builder = builder.Properties(properties.ToDictionary(property => property.Name, property => property.Schema));
        }

        if (requiredProperties is not null)
        {
            builder = builder.Required(requiredProperties.ToArray());
        }

        return builder.AdditionalProperties(additionalProperties);
    }

    /// <summary>
    /// Creates a JSON schema builder for a string type.
    /// </summary>
    public static JsonSchemaBuilder String()
        => new JsonSchemaBuilder().Type(SchemaValueType.String);

    /// <summary>
    /// Creates a string schema that surfaces the provided values as non-restrictive suggestions
    /// (via the "examples" annotation) while still allowing any custom string value. This is used
    /// for open-ended, extensible sets such as permissions and workflow activities, where dynamic
    /// or third-party values that are not part of the known list must remain valid.
    /// </summary>
    /// <param name="suggestedValues">The well-known values to surface as suggestions.</param>
    public static JsonSchemaBuilder SuggestedString(IEnumerable<string> suggestedValues)
    {
        var examples = Suggestions(suggestedValues);

        var builder = String();

        if (examples.Length > 0)
        {
            builder = builder.Examples(examples);
        }

        return builder;
    }

    /// <summary>
    /// Converts the provided values into JSON nodes suitable for use as schema "examples",
    /// allowing an existing string schema to surface non-restrictive suggestions.
    /// </summary>
    /// <param name="values">The values to convert into suggestion nodes.</param>
    public static JsonNode[] Suggestions(IEnumerable<string> values)
    {
        return values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => (JsonNode)value)
            .ToArray();
    }

    /// <summary>
    /// Applies the provided values as non-restrictive "examples" suggestions to the schema when any
    /// exist. Unlike <c>enum</c>, this surfaces the well-known values without rejecting custom or
    /// dynamically registered values that are not part of the known list.
    /// </summary>
    /// <param name="builder">The schema builder to augment.</param>
    /// <param name="values">The well-known values to surface as suggestions.</param>
    public static JsonSchemaBuilder WithSuggestions(this JsonSchemaBuilder builder, IEnumerable<string> values)
    {
        var examples = Suggestions(values);

        if (examples.Length > 0)
        {
            builder = builder.Examples(examples);
        }

        return builder;
    }

    /// <summary>
    /// Creates a schema builder that allows the provided schema or a null value.
    /// </summary>
    /// <param name="schema">The schema to make nullable.</param>
    public static JsonSchemaBuilder Nullable(JsonSchemaBuilder schema)
        => new JsonSchemaBuilder().AnyOf(schema, Null());

    /// <summary>
    /// Creates a JSON schema builder for an array of strings.
    /// </summary>
    /// <param name="minItems">The optional minimum number of items in the array.</param>
    public static JsonSchemaBuilder StringArray(int? minItems = null)
        => Array(String(), minItems);
}
