using Json.Schema;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas;

/// <summary>
/// Adds one settings object, such as <c>ProductAttributeSettings</c>, to the settings schema of a content part or field
/// another module owns. The fragment is combined with the settings schema of the part or field itself.
/// </summary>
public sealed class ContentSettingsSchemaDefinition : IContentSchemaDefinition
{
    /// <summary>
    /// The content field types of Orchard Core and CrestApps, for settings that every field can have.
    /// </summary>
    public static readonly IReadOnlyList<string> FieldTypes =
    [
        "TextField", "BooleanField", "NumericField", "DateField", "DateTimeField", "TimeField", "MultiTextField",
        "ContentPickerField", "UserPickerField", "LocalizationSetContentPickerField", "LinkField", "HtmlField",
        "MarkdownField", "TaxonomyField", "MediaField", "YoutubeField", "GeoPointField", "PhoneField", "AddressField",
    ];

    private readonly JsonSchemaBuilder _schema;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentSettingsSchemaDefinition"/> class.
    /// </summary>
    /// <param name="type">Whether the settings are on a part or a field.</param>
    /// <param name="name">The name of the content part or field type.</param>
    /// <param name="settingsName">The name of the settings object.</param>
    /// <param name="settings">The schema of the settings object.</param>
    public ContentSettingsSchemaDefinition(ContentDefinitionSchemaType type, string name, string settingsName, JsonSchemaBuilder settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(settingsName);
        ArgumentNullException.ThrowIfNull(settings);

        Type = type;
        Name = name;
        _schema = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties((settingsName, settings))
            .AdditionalProperties(true);
    }

    /// <inheritdoc/>
    public ContentDefinitionSchemaType Type { get; }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public ValueTask<JsonSchemaBuilder> GetSettingsSchemaAsync(CancellationToken cancellationToken = default)
        => ValueTask.FromResult(_schema);
}

/// <summary>
/// Registers settings schemas for content parts and fields.
/// </summary>
public static class ContentSettingsSchemaServiceCollectionExtensions
{
    /// <summary>
    /// Describes a settings object that content fields of the given types can have.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="settingsName">The name of the settings object.</param>
    /// <param name="settings">Builds the schema of the settings object.</param>
    /// <param name="fieldTypes">The field types.</param>
    public static IServiceCollection AddContentFieldSettingsSchema(this IServiceCollection services, string settingsName, Func<JsonSchemaBuilder> settings, IEnumerable<string> fieldTypes)
    {
        foreach (var fieldType in fieldTypes)
        {
            services.AddScoped<IContentSchemaDefinition>(_ => new ContentSettingsSchemaDefinition(ContentDefinitionSchemaType.Field, fieldType, settingsName, settings()));
        }

        return services;
    }

    /// <summary>
    /// Describes a settings object that a content part another module describes can have.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="partName">The name of the content part.</param>
    /// <param name="settingsName">The name of the settings object.</param>
    /// <param name="settings">Builds the schema of the settings object.</param>
    public static IServiceCollection AddContentPartSettingsSchema(this IServiceCollection services, string partName, string settingsName, Func<JsonSchemaBuilder> settings)
        => services.AddScoped<IContentSchemaDefinition>(_ => new ContentSettingsSchemaDefinition(ContentDefinitionSchemaType.Part, partName, settingsName, settings()));
}
