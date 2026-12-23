using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Represents the content definition recipe step base.
/// </summary>
public abstract class ContentDefinitionRecipeStepBase : IRecipeStep
{
    private readonly IEnumerable<IContentSchemaDefinition> _schemaDefinitions;
    private readonly IContentSchemaProvider _contentSchemaProvider;

    private JsonSchema _cached;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentDefinitionRecipeStepBase"/> class.
    /// </summary>
    /// <param name="schemaDefinitions">The registered content schema definitions used to compose the step schema.</param>
    /// <param name="contentSchemaProvider">The provider used to resolve dynamic enum values.</param>
    protected ContentDefinitionRecipeStepBase(
        IEnumerable<IContentSchemaDefinition> schemaDefinitions,
        IContentSchemaProvider contentSchemaProvider)
    {
        _schemaDefinitions = schemaDefinitions;
        _contentSchemaProvider = contentSchemaProvider;
    }

    /// <summary>
    /// Gets the name.
    /// </summary>
    public abstract string Name { get; }

    protected virtual IReadOnlyList<string> RequiredProperties => ["name"];

    /// <summary>
    /// Retrieves the schema async.
    /// </summary>
    public async ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        if (_cached is not null)
        {
            return _cached;
        }

        var partNames = await _contentSchemaProvider.GetPartNamesAsync(cancellationToken);
        var fieldTypeNames = await _contentSchemaProvider.GetFieldTypeNamesAsync(cancellationToken);

        var partsItem = await CreatePartsItemAsync(partNames, cancellationToken);
        var fieldsItem = await CreateFieldsItemAsync(fieldTypeNames, cancellationToken);

        _cached = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(Name).Description($"Recipe step discriminator. Must be '{Name}'.")),
                ("ContentTypes", BuildContentTypesArray(partsItem)),
                ("ContentParts", BuildContentPartsArray(fieldsItem)))
            .Required(RequiredProperties.ToArray())
            .AnyOf(
                new JsonSchemaBuilder().Required("ContentTypes"),
                new JsonSchemaBuilder().Required("ContentParts"))
            .AdditionalProperties(false)
            .Build();

        return _cached;
    }

    private static JsonSchemaBuilder BuildContentTypesArray(JsonSchemaBuilder partsItem)
    {
        return new JsonSchemaBuilder()
            .Description(
                "List of content types. "
                + "Fields must be attached through a content part whose PartName matches the content type's Name. "
                + "Those parts must also appear in the ContentPartFieldDefinitionRecords inside ContentParts. "
                + "Fields cannot be used directly in PartName.")
            .Type(SchemaValueType.Array)
            .Items(new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Technical content type name.")),
                    ("DisplayName", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Display name shown in the Orchard admin UI. When it is omitted, the 'ContentDefinition' step doesn't apply 'Settings' either.")),
                    ("Settings", TypeSettingsSchema().Description("Content type settings object, including standard Orchard ContentTypeSettings.")),
                    ("ContentTypePartDefinitionRecords", new JsonSchemaBuilder()
                        .Type(SchemaValueType.Array)
                        .Items(partsItem)
                        .Description("Parts attached to this content type.")))
                .Required("Name")
                .AdditionalProperties(true));
    }

    private static JsonSchemaBuilder TypeSettingsSchema()
    {
        return new JsonSchemaBuilder().AnyOf(
            new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("ContentTypeSettings", new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("Creatable", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether editors can create new items of this type.")),
                            ("Listable", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether items of this type appear in content lists.")),
                            ("Draftable", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether items of this type support drafts.")),
                            ("Versionable", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether multiple versions are retained.")),
                            ("Securable", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether item-level permissions are enabled.")),
                            ("Stereotype", new JsonSchemaBuilder().Type(SchemaValueType.String).Examples("Widget", "MenuItem", "Block", "DashboardWidget", "CustomSettings", "CustomUserSettings").Description("The stereotype of the type, which tells what its items are used for. Omit it for ordinary content.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The description of the type shown to editors.")),
                            ("Category", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The category that groups the type in block pickers.")),
                            ("ThumbnailPath", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The path of the thumbnail shown in block pickers.")))
                        .AdditionalProperties(false)
                        .Description("Standard Orchard Core content type settings.")),
                    ContentSettings(),
                    ("FullTextAspectSettings", RecipeStepSchemaBuilders.Object(
                        [
                            ("IncludeFullTextTemplate", RecipeStepSchemaBuilders.Boolean().Description("Whether 'FullTextTemplate' adds text to the full-text index.")),
                            ("FullTextTemplate", RecipeStepSchemaBuilders.String().Description("The Liquid template of the text added to the full-text index.")),
                            ("IncludeBodyAspect", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether the body of the content item is added to the full-text index.")),
                            ("IncludeDisplayText", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether the display text of the content item is added to the full-text index.")),
                        ],
                        additionalProperties: false)
                        .Description("What the full-text index holds for the items of the type.")),
                    ("GraphQLContentTypeSettings", RecipeStepSchemaBuilders.Object(
                        [
                            ("Hidden", RecipeStepSchemaBuilders.Boolean().Description("Whether the type is left out of the GraphQL schema.")),
                        ],
                        additionalProperties: false)
                        .Description("How GraphQL exposes the type.")))
                .AdditionalProperties(true),
            new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .AdditionalProperties(true));
    }

    private static JsonSchemaBuilder BuildContentPartsArray(JsonSchemaBuilder fieldsItem)
    {
        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Array)
            .Items(new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Reusable content part name.")),
                    ("Settings", PartDefinitionSettingsSchema()),
                    ("ContentPartFieldDefinitionRecords", new JsonSchemaBuilder()
                        .Type(SchemaValueType.Array)
                        .Items(fieldsItem)
                        .Description("Field definitions that belong to this reusable part.")))
                .Required("Name")
                .AdditionalProperties(true));
    }

    private static JsonSchemaBuilder PartDefinitionSettingsSchema()
        => RecipeStepSchemaBuilders.Object(
            [
                ("ContentPartSettings", RecipeStepSchemaBuilders.Object(
                    [
                        ("Attachable", RecipeStepSchemaBuilders.Boolean().Description("Whether editors can attach the part to any content type.")),
                        ("Reusable", RecipeStepSchemaBuilders.Boolean().Description("Whether the part can be attached several times to a content type.")),
                        ("DisplayName", RecipeStepSchemaBuilders.String().Description("Display label shown in the admin UI.")),
                        ("Description", RecipeStepSchemaBuilders.String().Description("Administrative description shown to editors.")),
                        ("DefaultPosition", RecipeStepSchemaBuilders.String().Description("The position of the part when it is attached to a content type.")),
                    ],
                    additionalProperties: false)
                    .Description("Standard Orchard Core content part settings.")),
                ContentSettings(),
            ])
            .Description("Part definition settings, including part-specific settings envelopes.");

    private static (string Name, JsonSchemaBuilder Schema) ContentSettings()
        => ("ContentSettings", RecipeStepSchemaBuilders.Object(
            [
                ("IsSystemDefined", RecipeStepSchemaBuilders.Boolean().Description("Whether the definition belongs to a module, so the admin UI doesn't let users edit or delete it.")),
            ],
            additionalProperties: false)
            .Description("Settings shared by content types and content parts."));

    // The index settings of an attached part or of a field, one object per search provider.
    private static (string Name, JsonSchemaBuilder Schema)[] ContentIndexSettings()
        =>
        [
            ("LuceneContentIndexSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Included", RecipeStepSchemaBuilders.Boolean().Description("Whether Lucene indexes the part or field.")),
                    ("Stored", RecipeStepSchemaBuilders.Boolean().Description("Whether the value is stored in the index.")),
                    ("Keyword", RecipeStepSchemaBuilders.Boolean().Description("Whether the value is indexed as one keyword instead of analyzed text.")),
                ],
                additionalProperties: false)
                .Description("How Lucene indexes the part or field.")),
            ("ElasticContentIndexSettings", IncludedOnly("Elasticsearch")),
            ("AzureAISearchContentIndexSettings", IncludedOnly("Azure AI Search")),
        ];

    private static JsonSchemaBuilder IncludedOnly(string provider)
        => RecipeStepSchemaBuilders.Object(
            [
                ("Included", RecipeStepSchemaBuilders.Boolean().Description($"Whether {provider} indexes the part or field.")),
            ],
            additionalProperties: false)
            .Description($"How {provider} indexes the part or field.");

    private async ValueTask<JsonSchemaBuilder> CreatePartsItemAsync(IEnumerable<string> knownPartNames, CancellationToken cancellationToken)
    {
        var result = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("PartName", new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Examples(RecipeStepSchemaBuilders.Suggestions(knownPartNames))
                    .Description("Attached part type name. Known part names are surfaced as suggestions, but any custom part name is allowed.")),
                ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Attachment name used on the content type. Usually matches PartName.")),
                ("Settings", GenericSubSettings(
                    "ContentTypePartSettings",
                    [
                        .. ContentIndexSettings(),
                        ("GraphQLContentTypePartSettings", RecipeStepSchemaBuilders.Object(
                            [
                                ("Collapse", RecipeStepSchemaBuilders.Boolean().Description("Whether the fields of the part appear on the content item in GraphQL.")),
                                ("Hidden", RecipeStepSchemaBuilders.Boolean().Description("Whether the part is left out of the GraphQL schema.")),
                                ("PreventFieldNameCollision", RecipeStepSchemaBuilders.Boolean().Description("Whether the names of collapsed fields start with the name of the part, so they don't collide.")),
                            ],
                            additionalProperties: false)
                            .Description("How GraphQL exposes the part.")),
                    ]).Description("Attachment settings for this part on the content type.")))
            .Required("PartName", "Name")
            .AdditionalProperties(true);

        var fragments = await GatherFragmentsByNameAsync(ContentDefinitionSchemaType.Part, cancellationToken);

        if (fragments.Count > 0)
        {
            result = result.AllOf(CreateConditionalSettingsSchemas("PartName", fragments).ToArray());
        }

        return result;
    }

    private async ValueTask<JsonSchemaBuilder> CreateFieldsItemAsync(IEnumerable<string> fieldTypeNames, CancellationToken cancellationToken)
    {
        var result = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("FieldName", new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Examples(RecipeStepSchemaBuilders.Suggestions(fieldTypeNames))
                    .Description("Field type name. Known Orchard field types are surfaced as suggestions, but any custom field type name is allowed.")),
                ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Field name used inside the content part.")),
                ("Settings", GenericSubSettings("ContentPartFieldSettings", ContentIndexSettings()).Description("Field definition settings, including Orchard placement/editor settings and field-specific settings envelopes.")))
            .Required("FieldName", "Name")
            .AdditionalProperties(true);

        var fragments = await GatherFragmentsByNameAsync(ContentDefinitionSchemaType.Field, cancellationToken);

        if (fragments.Count > 0)
        {
            result = result.AllOf(CreateConditionalSettingsSchemas("FieldName", fragments).ToArray());
        }

        return result;
    }

    private static JsonSchemaBuilder GenericSubSettings(string key, IEnumerable<(string Name, JsonSchemaBuilder Schema)> otherSettings)
    {
        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
            [
                (key, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .Properties(
                        ("DisplayName", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Display label shown in the admin UI.")),
                        ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Administrative description shown to editors.")),
                        ("Position", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Placement position used by Orchard when rendering the part or field.")),
                        ("DisplayMode", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Display mode selected for the part or field.")),
                        ("Editor", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Editor name used to edit the part or field.")))
                    .AdditionalProperties(false)
                    .Description($"Standard Orchard settings stored under '{key}'.")),
                .. otherSettings,
            ])
            .AdditionalProperties(true);
    }

    private static IEnumerable<JsonSchemaBuilder> CreateConditionalSettingsSchemas(
        string propertyName,
        IReadOnlyDictionary<string, IReadOnlyList<JsonSchemaBuilder>> fragmentsByName)
    {
        return fragmentsByName
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new JsonSchemaBuilder()
                .If(new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .Properties((propertyName, new JsonSchemaBuilder().Const(pair.Key)))
                    .Required(propertyName))
                .Then(new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .Properties(("Settings", MergeFragments(pair.Value)))
                    .AdditionalProperties(true)));
    }

    private async ValueTask<IReadOnlyDictionary<string, IReadOnlyList<JsonSchemaBuilder>>> GatherFragmentsByNameAsync(
        ContentDefinitionSchemaType target,
        CancellationToken cancellationToken)
    {
        var collected = new Dictionary<string, List<JsonSchemaBuilder>>(StringComparer.OrdinalIgnoreCase);

        foreach (var schemaDefinition in _schemaDefinitions)
        {
            if (schemaDefinition.Type == target)
            {
                if (!collected.TryGetValue(schemaDefinition.Name, out var fragments))
                {
                    fragments = [];
                    collected[schemaDefinition.Name] = fragments;
                }

                fragments.Add(await schemaDefinition.GetSettingsSchemaAsync(cancellationToken));
            }
        }

        return collected.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<JsonSchemaBuilder>)pair.Value,
            StringComparer.OrdinalIgnoreCase);
    }

    private static JsonSchemaBuilder MergeFragments(IReadOnlyList<JsonSchemaBuilder> fragments)
    {
        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AllOf(fragments.ToArray())
            .AdditionalProperties(true);
    }
}
