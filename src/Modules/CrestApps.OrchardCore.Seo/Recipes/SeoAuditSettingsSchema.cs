using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Seo.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.Seo.Recipes;

/// <summary>
/// Describes the <c>SeoAuditSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class SeoAuditSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(SeoAuditSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("When pages are audited for search engines and AI answers, which checks run, and the thresholds of the content checks.")
            .Properties(
                (nameof(SeoAuditSettings.AuditOnPublish), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(true).Description("Whether a page is audited a few minutes after it is published.")),
                (nameof(SeoAuditSettings.ReauditDays), new JsonSchemaBuilder().Type(SchemaValueType.Integer).Default(SeoAuditSettings.DefaultReauditDays).Minimum(1).Maximum(365).Description("How many days an audit stays current.")),
                (nameof(SeoAuditSettings.PagesPerRun), new JsonSchemaBuilder().Type(SchemaValueType.Integer).Default(20).Minimum(1).Maximum(200).Description("The most pages the background task audits each time it runs, every five minutes.")),
                (nameof(SeoAuditSettings.ContentTypes), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The content types audited; empty audits every content type whose items have pages.")),
                (nameof(SeoAuditSettings.DisabledChecks), new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The ids of the checks turned off, such as content.readability.")),
                (nameof(SeoAuditSettings.MinimumWords), new JsonSchemaBuilder().Type(SchemaValueType.Integer).Default(300).Minimum(0).Description("The fewest words of a page.")),
                (nameof(SeoAuditSettings.MinimumCornerstoneWords), new JsonSchemaBuilder().Type(SchemaValueType.Integer).Default(900).Minimum(0).Description("The fewest words of a cornerstone page.")),
                (nameof(SeoAuditSettings.MaximumSectionWords), new JsonSchemaBuilder().Type(SchemaValueType.Integer).Default(300).Minimum(50).Description("The most words of a section without a subheading.")),
                (nameof(SeoAuditSettings.MinimumReadingEase), new JsonSchemaBuilder().Type(SchemaValueType.Integer).Default(60).Minimum(0).Maximum(100).Description("The lowest Flesch Reading Ease of English text.")))
            .AdditionalProperties(true);
}
