using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Seo.AICrawlers;
using CrestApps.OrchardCore.Seo.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.Seo.Recipes;

/// <summary>
/// Describes the <c>AICrawlerSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class AICrawlerSettingsSchema : SiteSettingsSchemaBase
{
    private static readonly string[] _policies = [nameof(AICrawlerPolicy.NoRule), nameof(AICrawlerPolicy.Allow), nameof(AICrawlerPolicy.Disallow)];

    public override string Name => nameof(AICrawlerSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("What robots.txt tells the crawlers of AI companies. NoRule writes nothing; Allow lets them read the site except the disallowed paths; Disallow asks them not to read it.")
            .Properties(
                (nameof(AICrawlerSettings.SearchPolicy), Policy("The policy of the crawlers that cite pages in AI search answers, such as OAI-SearchBot and Claude-SearchBot.")),
                (nameof(AICrawlerSettings.UserFetchPolicy), Policy("The policy of the assistants that open a page for a person, such as ChatGPT-User and Claude-User.")),
                (nameof(AICrawlerSettings.TrainingPolicy), Policy("The policy of the crawlers that collect pages to train AI models, such as GPTBot and ClaudeBot.")),
                (nameof(AICrawlerSettings.UseTokenPolicy), Policy("The policy of the AI use tokens, such as Google-Extended and Applebot-Extended.")),
                (nameof(AICrawlerSettings.Overrides), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .AdditionalProperties(Policy("The policy of the crawler."))
                    .Description("The policy of single crawlers, keyed by user agent, which replaces the policy of their kind.")),
                (nameof(AICrawlerSettings.CustomCrawlers), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(AICrawler.UserAgent), new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern("^[A-Za-z0-9._-]+$").Description("The user agent token written after User-agent:, such as ExampleBot.")),
                            (nameof(AICrawler.Owner), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The company that runs the crawler.")),
                            (nameof(AICrawler.Purpose), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<AICrawlerPurpose>()).Description("What the crawler fetches pages for; it follows the policy of this kind.")),
                            (nameof(AICrawler.DocumentationUrl), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The URL of the owner's page about the crawler.")))
                        .Required(nameof(AICrawler.UserAgent), nameof(AICrawler.Purpose)))
                    .Description("Crawlers added to the ones the site knows. A user agent the site already knows is ignored.")),
                (nameof(AICrawlerSettings.DisallowedPaths), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The paths the allowed AI crawlers may still not read, such as /members.")),
                (nameof(AICrawlerSettings.WriteContentSignals), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Default(false)
                    .Description("Whether robots.txt carries a Content-Signal line (ai-input and ai-train) that states the same choices.")))
            .AdditionalProperties(true);

    private static JsonSchemaBuilder Policy(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(_policies).Default(nameof(AICrawlerPolicy.NoRule)).Description(description);
}
