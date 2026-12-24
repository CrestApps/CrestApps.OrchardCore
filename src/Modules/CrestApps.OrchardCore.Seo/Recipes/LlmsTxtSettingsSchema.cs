using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Seo.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.Seo.Recipes;

/// <summary>
/// Describes the <c>LlmsTxtSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class LlmsTxtSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(LlmsTxtSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The llms.txt and llms-full.txt files and the Markdown versions of pages offered to AI agents.")
            .Properties(
                (nameof(LlmsTxtSettings.Enabled), Boolean(false, "Whether the site serves /llms.txt.")),
                (nameof(LlmsTxtSettings.FullEnabled), Boolean(false, "Whether the site serves /llms-full.txt, with the full Markdown of each listed page.")),
                (nameof(LlmsTxtSettings.MarkdownPagesEnabled), Boolean(false, "Whether pages are served as Markdown at their URL with .md added and to requests that accept text/markdown.")),
                (nameof(LlmsTxtSettings.AdvertiseMarkdown), Boolean(true, "Whether pages point to their Markdown version with a link element and a Link header.")),
                (nameof(LlmsTxtSettings.Title), Text("The title of the file. The site name is used when it is empty.")),
                (nameof(LlmsTxtSettings.Summary), Text("A short summary of the site, written as a block quote.")),
                (nameof(LlmsTxtSettings.Details), Text("Markdown written after the summary.")),
                (nameof(LlmsTxtSettings.KeyLinksTitle), Text("The heading of the key links section.")),
                (nameof(LlmsTxtSettings.KeyLinks), Text("The key links, one per line, as [Title](/path) or [Title](/path): notes.")),
                (nameof(LlmsTxtSettings.ContentTypes), Names("The content types listed, one section each.")),
                (nameof(LlmsTxtSettings.OptionalContentTypes), Names("The content types listed in the Optional section.")),
                (nameof(LlmsTxtSettings.ItemsPerType), Integer(LlmsTxtSettings.DefaultItemsPerType, 1, LlmsTxtSettings.MaxItemsPerType, "How many items, most recently changed first, each content type lists.")),
                (nameof(LlmsTxtSettings.FullMaxItems), Integer(200, 1, 5000, "The most pages llms-full.txt writes in full.")),
                (nameof(LlmsTxtSettings.FullMaxKilobytes), Integer(2048, 16, 20480, "The largest size of llms-full.txt, in kilobytes.")),
                (nameof(LlmsTxtSettings.CacheMinutes), Integer(60, 1, 1440, "How long the files are cached, in minutes.")))
            .AdditionalProperties(true);

    private static JsonSchemaBuilder Boolean(bool defaultValue, string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(defaultValue).Description(description);

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

    private static JsonSchemaBuilder Names(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description(description);

    private static JsonSchemaBuilder Integer(int defaultValue, int minimum, int maximum, string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Default(defaultValue).Minimum(minimum).Maximum(maximum).Description(description);
}
