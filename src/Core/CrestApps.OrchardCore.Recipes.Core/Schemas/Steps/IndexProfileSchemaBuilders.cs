using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Builds the schemas of the search index profiles that the Orchard Core indexing steps create.
/// </summary>
internal static class IndexProfileSchemaBuilders
{
    /// <summary>
    /// Builds the schema of the <c>Properties</c> of an index profile, which holds its settings under the name of their type.
    /// </summary>
    public static JsonSchemaBuilder Properties()
        => RecipeStepSchemaBuilders.Object(
            [
                ("ContentIndexMetadata", RecipeStepSchemaBuilders.Object(ContentProperties())
                    .Description("What a profile of the 'Content' type indexes.")),
                ("LuceneIndexMetadata", RecipeStepSchemaBuilders.Object(
                    [
                        AnalyzerName(),
                        ("StoreSourceData", RecipeStepSchemaBuilders.Boolean().Description("Whether the index stores the source of the documents.")),
                        ("IndexMappings", RecipeStepSchemaBuilders.Object(
                            [
                                ("KeyFieldName", RecipeStepSchemaBuilders.String().Description("The name of the field that identifies a document.")),
                                ("Fields", RecipeStepSchemaBuilders.StringArray().Description("The names of the indexed fields.")),
                            ])
                            .Description("The fields of the index. The site fills them in, so they can be omitted.")),
                    ])
                    .Description("The settings of a Lucene index.")),
                ("LuceneIndexDefaultQueryMetadata", RecipeStepSchemaBuilders.Object(
                    [
                        ("DefaultVersion", RecipeStepSchemaBuilders.String().Description("The Lucene version used to parse queries. Omit it for the default version.")),
                        QueryAnalyzerName(),
                        ("AllowLuceneQueries", RecipeStepSchemaBuilders.Boolean().Description("Whether the search page accepts the Lucene query syntax.")),
                        DefaultSearchFields(),
                    ])
                    .Description("How the search page queries a Lucene index.")),
                ("ElasticsearchIndexMetadata", RecipeStepSchemaBuilders.Object(
                    [
                        AnalyzerName(),
                        ("StoreSourceData", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether the index stores the source of the documents.")),
                        ("IndexMappings", RecipeStepSchemaBuilders.Object(
                            [
                                ("KeyFieldName", RecipeStepSchemaBuilders.String().Description("The name of the field that identifies a document.")),
                                ("Mapping", RecipeStepSchemaBuilders.Object().Description("The Elasticsearch type mapping of the index.")),
                            ])
                            .Description("The mappings of the index. The site fills them in, so they can be omitted.")),
                    ])
                    .Description("The settings of an Elasticsearch index.")),
                ("ElasticsearchDefaultQueryMetadata", RecipeStepSchemaBuilders.Object(
                    [
                        QueryAnalyzerName(),
                        DefaultSearchFields(),
                        ("SearchType", RecipeStepSchemaBuilders.String().Examples("query_string", "custom").Description("How the search page queries the index: 'query_string' (when omitted) accepts the Elasticsearch query string syntax, 'custom' runs 'DefaultQuery', and an empty value matches the searched text in the default fields.")),
                        ("DefaultQuery", RecipeStepSchemaBuilders.String().Description("The Elasticsearch query run when 'SearchType' is 'custom'. It supports Liquid.")),
                    ])
                    .Description("How the search page queries an Elasticsearch index.")),
                ("AzureAISearchIndexMetadata", RecipeStepSchemaBuilders.Object(AzureAISearchProperties())
                    .Description("The settings of an Azure AI Search index.")),
                ("AzureAISearchDefaultQueryMetadata", RecipeStepSchemaBuilders.Object(
                    [
                        QueryAnalyzerName(),
                        DefaultSearchFields(),
                    ])
                    .Description("How the search page queries an Azure AI Search index.")),
            ])
            .Description("The settings of the index profile, under the name of their type. Set those of its provider and type.");

    /// <summary>
    /// Builds the properties that select the indexed content items, read from an index profile of the <c>Content</c> type.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema)[] ContentProperties()
        =>
        [
            ("IndexLatest", RecipeStepSchemaBuilders.Boolean().Description("Whether the latest version of the content items is indexed, drafts included, instead of the published one.")),
            ("IndexedContentTypes", RecipeStepSchemaBuilders.StringArray().Description("The names of the indexed content types.")),
            ("Culture", RecipeStepSchemaBuilders.String().Description("The culture of the indexed content items, or 'any' for all of them.")),
        ];

    /// <summary>
    /// Builds the properties of an Azure AI Search index.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema)[] AzureAISearchProperties()
        =>
        [
            AnalyzerName(),
            ("IndexMappings", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                [
                    ("IndexingKey", RecipeStepSchemaBuilders.String().Description("The key of the indexed value.")),
                    ("AzureFieldKey", RecipeStepSchemaBuilders.String().Description("The name of the field in the Azure AI Search index.")),
                    ("Type", RecipeStepSchemaBuilders.String().Enum("Integer", "Text", "DateTime", "Boolean", "Number", "GeoPoint", "Complex", "Vector").Description("The type of the field.")),
                    ("IsKey", RecipeStepSchemaBuilders.Boolean().Description("Whether the field identifies a document.")),
                    ("IsCollection", RecipeStepSchemaBuilders.Boolean().Description("Whether the field holds several values.")),
                    ("IsSuggester", RecipeStepSchemaBuilders.Boolean().Description("Whether the field is used for suggestions.")),
                    ("IsFilterable", RecipeStepSchemaBuilders.Boolean().Description("Whether the field can be used in filters.")),
                    ("IsSortable", RecipeStepSchemaBuilders.Boolean().Description("Whether the field can be used to sort.")),
                    ("IsHidden", RecipeStepSchemaBuilders.Boolean().Description("Whether the field is left out of the results.")),
                    ("IsFacetable", RecipeStepSchemaBuilders.Boolean().Description("Whether the field can be used in facets.")),
                    ("IsSearchable", RecipeStepSchemaBuilders.Boolean().Description("Whether the field is searched as full text.")),
                    ("VectorInfo", RecipeStepSchemaBuilders.Object(
                        [
                            ("Dimensions", RecipeStepSchemaBuilders.Integer().Description("The number of dimensions of the vectors.")),
                            ("VectorSearchConfiguration", RecipeStepSchemaBuilders.String().Description("The name of the vector search profile of the field.")),
                        ])
                        .Description("The settings of a vector field.")),
                    ("SubFields", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object()).Description("The fields of a field of the 'Complex' type.")),
                ]))
                .Description("The fields of the index. The site fills in those of a profile of the 'Content' type.")),
            ("VectorSearchMappings", RecipeStepSchemaBuilders.Object(
                [
                    ("Profiles", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Name", RecipeStepSchemaBuilders.String().Description("The name of the profile.")),
                            ("AlgorithmConfigurationName", RecipeStepSchemaBuilders.String().Description("The name of the algorithm of the profile.")),
                            ("VectorizerName", RecipeStepSchemaBuilders.String().Description("The name of the vectorizer of the profile.")),
                            ("CompressionName", RecipeStepSchemaBuilders.String().Description("The name of the compression of the profile.")),
                        ])).Description("The vector search profiles.")),
                    ("Algorithms", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Name", RecipeStepSchemaBuilders.String().Description("The name of the algorithm.")),
                            ("Kind", RecipeStepSchemaBuilders.String().Enum("hnsw", "exhaustiveKnn").Default("hnsw").Description("The kind of the algorithm.")),
                        ])).Description("The vector search algorithms.")),
                ])
                .Description("The vector search settings of the index.")),
        ];

    /// <summary>
    /// Builds the property that names the analyzer of the indexed text.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema) AnalyzerName()
        => ("AnalyzerName", RecipeStepSchemaBuilders.String().Description("The name of the analyzer of the indexed text. Omit it for the default analyzer of the provider."));

    /// <summary>
    /// Builds the property that names the analyzer of the searched text.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema) QueryAnalyzerName()
        => ("QueryAnalyzerName", RecipeStepSchemaBuilders.String().Description("The name of the analyzer of the searched text."));

    /// <summary>
    /// Builds the property that lists the searched fields.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema) DefaultSearchFields()
        => ("DefaultSearchFields", RecipeStepSchemaBuilders.StringArray().Description("The names of the fields the search page searches."));
}
